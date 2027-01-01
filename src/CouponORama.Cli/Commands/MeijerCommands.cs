using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Rules;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;
using CouponORama.Core.Sync;

namespace CouponORama.Cli.Commands;

/// <summary>The commands that act on the mPerks account: <c>sync</c>, <c>clip</c> and <c>unclip</c>.</summary>
public static class MeijerCommands
{
    /// <summary>Runs <c>sync [--yes]</c>. Returns the process exit code.</summary>
    public static async Task<int> SyncAsync(string dataPath, string sessionPath, bool yes, DateOnly today)
    {
        return await WithClientAsync(sessionPath, async client =>
        {
            // The latest wait announced by the workflow; the countdown reads it just before each delay.
            var currentWait = WaitKind.Pause;
            var interactive = !Console.IsOutputRedirected;
            var env = new SyncEnvironment(TimeProvider.System, Random.Shared.NextDouble,
                (span, token) => CountdownDelay(span, currentWait, interactive, token));
            var workflow = new SyncWorkflow(new AnnouncingAccount(client), new DataFiles(dataPath), env);

            SyncPreparation preparation;
            try
            {
                Console.WriteLine("Checking receipts from the last 45 days…");
                preparation = await workflow.PrepareAsync();
            }
            catch (ClipRulesMissingException ex)
            {
                Console.Error.WriteLine($$"""
                    No clip rules found at {{ex.Path}}.
                    Create it, for example:
                    { "departments": ["Dairy"], "allowKeywords": ["tide"], "blockKeywords": ["baby"] }
                    """);
                return 1;
            }

            var receipts = preparation.ReceiptCheck;
            Console.WriteLine(receipts.NewReceipts == 0
                ? "No new receipts."
                : $"{receipts.NewReceipts} new {(receipts.NewReceipts == 1 ? "receipt" : "receipts")}, "
                  + $"${receipts.MperksSavings.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} in mPerks savings.");

            foreach (var warning in preparation.Warnings)
                Console.WriteLine($"Warning: {warning}");

            var plan = preparation.Plan;
            PrintPreview(plan, preparation.Settings.ClipBudget);
            if (plan.ToClip.Count == 0)
            {
                Console.WriteLine(plan.OverBudget > 0
                    ? $"Clip budget reached: {preparation.ClippedOnAccount} coupons already clipped (budget {preparation.Settings.ClipBudget})."
                    : "Nothing to clip.");
                return 0;
            }

            if (!yes)
            {
                if (Console.IsInputRedirected)
                {
                    Console.WriteLine("Not clipping: run with --yes to clip without asking.");
                    return ExitNotConfirmed;
                }
                Console.Write($"Clip these {plan.ToClip.Count} coupons? [y/N] ");
                var answer = Console.ReadLine()?.Trim();
                if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
                    return 0;   // the owner chose not to clip
            }

            var estimate = ClipPacing.From(preparation.Settings).Estimate(plan.ToClip.Count);
            Console.WriteLine(estimate > TimeSpan.Zero
                ? $"About {FormatEstimate(estimate)} with pauses. Press Ctrl+C to stop."
                : "Press Ctrl+C to stop.");

            using var cts = new CancellationTokenSource();
            ConsoleCancelEventHandler handler = (_, e) =>
            {
                if (cts.IsCancellationRequested) return;   // second press: let the process exit
                e.Cancel = true;
                cts.Cancel();
                Console.WriteLine();
                Console.WriteLine("Stopping after this coupon…");
            };
            Console.CancelKeyPress += handler;
            ClipRunResult result;
            var clippedSoFar = 0;
            try
            {
                result = await workflow.ClipAsync(preparation, e =>
                {
                    switch (e)
                    {
                        case CouponClipped clipped:
                            clippedSoFar++;
                            Console.WriteLine($"✓ {CliText.Truncate(clipped.Coupon.Title, ProgressTitleWidth)}");
                            break;
                        case ClipRefused refused:
                            Console.WriteLine($"✗ {CliText.Truncate(refused.Coupon.Title, ProgressTitleWidth)}: {refused.Result.Message} (code {refused.Result.Code})");
                            break;
                        case Waiting waiting:
                            currentWait = waiting.Kind;
                            break;   // the countdown (or its one-line message) is printed by CountdownDelay
                    }
                }, cts.Token);
            }
            catch (Exception)
            {
                // Something interrupted clipping (for example an expired sign-in): say what was done, then rethrow.
                Console.WriteLine($"Clipped {clippedSoFar} of {plan.ToClip.Count} before clipping was interrupted.");
                throw;
            }
            finally
            {
                Console.CancelKeyPress -= handler;
            }

            var clippedCount = result.Outcomes.Count(o => o.Result.Success);
            Console.WriteLine($"Clipped {clippedCount} of {plan.ToClip.Count}.");
            if (result.StoppedAtLimit)
                Console.WriteLine(
                    $"Stopped: Meijer refused further clips (probably the Clip limit). {result.NotAttempted} coupons were not clipped.");
            if (result.Stopped)
                Console.WriteLine($"Stopped by you. {result.NotAttempted} coupons were not clipped.");
            return 0;
        });
    }

    /// <summary>
    /// Waits <paramref name="span"/>. On a console it shows a live countdown that updates in place every
    /// second; when output is redirected it prints one line instead. Throws <see cref="OperationCanceledException"/>
    /// if <paramref name="ct"/> is cancelled.
    /// </summary>
    private static async Task CountdownDelay(TimeSpan span, WaitKind kind, bool interactive, CancellationToken ct)
    {
        if (!interactive)
        {
            Console.WriteLine(kind == WaitKind.Break
                ? $"Break: {FormatClock(span)}, clipping resumes after…"
                : $"Waiting {(int)Math.Round(span.TotalSeconds)} s…");
            await Task.Delay(span, ct);
            return;
        }

        var end = TimeProvider.System.GetUtcNow() + span;
        try
        {
            while (true)
            {
                var left = end - TimeProvider.System.GetUtcNow();
                if (left <= TimeSpan.Zero) break;
                var shown = TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds));
                Console.Write(kind == WaitKind.Break
                    ? $"\rBreak: {FormatClock(shown)} left, clipping resumes after   "
                    : $"\rNext coupon in {(int)shown.TotalSeconds} s   ");
                await Task.Delay(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), ct);
            }
        }
        finally
        {
            Console.Write("\r" + new string(' ', 60) + "\r");
        }
    }

    private static string FormatClock(TimeSpan span) => $"{(int)span.TotalMinutes}:{span.Seconds:00}";

    /// <summary>"33 minutes", "1 minute" or "45 seconds": the estimate rounded up for display.</summary>
    private static string FormatEstimate(TimeSpan total)
    {
        if (total < TimeSpan.FromMinutes(1))
            return $"{(int)Math.Ceiling(total.TotalSeconds)} seconds";
        var minutes = (int)Math.Ceiling(total.TotalMinutes);
        return minutes == 1 ? "1 minute" : $"{minutes} minutes";
    }

    /// <summary>Runs <c>clip &lt;id&gt;</c> (or <c>unclip &lt;id&gt;</c> when <paramref name="clip"/> is false).</summary>
    public static Task<int> ClipAsync(string dataPath, string sessionPath, string couponId, bool clip) =>
        WithClientAsync(sessionPath, async client =>
        {
            var outcome = await ManualClip.RunAsync(client, new DataFiles(dataPath), TimeProvider.System, couponId, clip);
            if (!outcome.Result.Success)
            {
                Console.Error.WriteLine($"Error: Meijer refused: {outcome.Result.Message} (code {outcome.Result.Code})");
                return 1;
            }

            Console.WriteLine($"{(clip ? "Clipped" : "Unclipped")}: {outcome.Title}");
            if (clip && !outcome.Cached)
                Console.WriteLine("Not logged: coupon not in the cache; run sync first.");
            return 0;
        });

    /// <summary>
    /// Signs in from the saved session and runs <paramref name="run"/>, turning Meijer and network
    /// errors into exit code 1.
    /// </summary>
    private static async Task<int> WithClientAsync(string sessionPath, Func<MeijerClient, Task<int>> run)
    {
        var session = SessionCommands.RequireSession(sessionPath);
        using var http = new HttpClient();
        try
        {
            return await run(new MeijerClient(http, session));
        }
        catch (MeijerAuthException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is MeijerApiException or HttpRequestException or TaskCanceledException)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    /// <summary>Prints the fetch message just before the Coupons are fetched, so it never appears when the Clip rules are missing.</summary>
    private sealed class AnnouncingAccount(IMperksAccount inner) : IMperksAccount
    {
        public Task<IReadOnlyList<Coupon>> GetCouponsAsync(CancellationToken ct = default)
        {
            Console.WriteLine("Fetching coupons from your mPerks account…");
            return inner.GetCouponsAsync(ct);
        }

        public Task<IReadOnlyList<PastPurchase>> GetPastPurchasesAsync(CancellationToken ct = default)
        {
            Console.WriteLine("Fetching your past purchases…");
            return inner.GetPastPurchasesAsync(ct);
        }

        public Task<IReadOnlyList<string>> ListReceiptIdsAsync(DateOnly since, CancellationToken ct = default) =>
            inner.ListReceiptIdsAsync(since, ct);

        public Task<Receipt> GetReceiptAsync(string id, CancellationToken ct = default) => inner.GetReceiptAsync(id, ct);

        public Task<IReadOnlyList<PastPurchase>> LookUpProductsAsync(IReadOnlyList<string> upcs, CancellationToken ct = default) =>
            inner.LookUpProductsAsync(upcs, ct);

        public Task<ClipResult> ClipAsync(string couponId, CancellationToken ct = default) => inner.ClipAsync(couponId, ct);
        public Task<ClipResult> UnclipAsync(string couponId, CancellationToken ct = default) => inner.UnclipAsync(couponId, ct);
    }

    private const int ProgressTitleWidth = 80;

    /// <summary>Exit code when Coupons matched but nothing was clipped because there was no one to confirm (input redirected, no --yes).</summary>
    private const int ExitNotConfirmed = 2;

    // Preview column widths; a row comes to about 120 characters.
    private const int ValueWidth = 10, TierWidth = 4, DepartmentWidth = 24, WhyWidth = 16, CouponWidth = 53;

    private static void PrintPreview(ClipPlan plan, int clipBudget)
    {
        if (plan.ToClip.Count > 0)
        {
            Console.WriteLine($"{"#",2}  {"Value",-ValueWidth}  {"Ends",-5}  {"Tier",-TierWidth}  {"Department",-DepartmentWidth}  {"Why",-WhyWidth}  Coupon");
            var row = 0;
            foreach (var planned in plan.ToClip)
            {
                var c = planned.Coupon;
                Console.WriteLine(
                    $"{++row,2}  {Cell(c.DescribeDiscount(), ValueWidth)}  {c.ExpiresOn:MM/dd}  {planned.Match.Tier,-TierWidth}  " +
                    $"{Cell(SyncPreview.Department(planned), DepartmentWidth)}  {Cell(planned.Match.Reason, WhyWidth)}  " +
                    CliText.Truncate($"{c.Title} {c.Description}".Trim(), CouponWidth));
            }
        }
        Console.WriteLine(
            $"{plan.ToClip.Count} coupons match · {plan.Blocked} skipped (blocked) · " +
            $"{plan.AlreadyClipped} already clipped · {plan.NotMatched} not matched" +
            (plan.OverBudget > 0 ? $" · {plan.OverBudget} over Clip budget ({clipBudget})" : ""));
    }

    private static string Cell(string text, int width) => CliText.Truncate(text, width).PadRight(width);
}
