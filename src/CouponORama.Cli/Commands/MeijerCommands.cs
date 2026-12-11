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
            var workflow = new SyncWorkflow(new AnnouncingAccount(client), new DataFiles(dataPath), SyncEnvironment.Real);

            SyncPreparation preparation;
            try
            {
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
                    return 0;
                }
                Console.Write($"Clip these {plan.ToClip.Count} coupons? [y/N] ");
                var answer = Console.ReadLine()?.Trim();
                if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
                    return 0;
            }

            var estimate = ClipPacing.From(preparation.Settings).Estimate(plan.ToClip.Count);
            if (estimate > TimeSpan.Zero)
                Console.WriteLine($"About {FormatEstimate(estimate)} with pauses.");

            var result = await workflow.ClipAsync(preparation, e =>
            {
                switch (e)
                {
                    case CouponClipped clipped:
                        Console.WriteLine($"✓ {CliText.Truncate(clipped.Coupon.Title, ProgressTitleWidth)}");
                        break;
                    case ClipRefused refused:
                        Console.WriteLine($"✗ {CliText.Truncate(refused.Coupon.Title, ProgressTitleWidth)}: {refused.Result.Message} (code {refused.Result.Code})");
                        break;
                    case Waiting { Kind: WaitKind.Break } waiting:
                        Console.WriteLine($"Break: {(int)waiting.Length.TotalMinutes}:{waiting.Length.Seconds:00}, clipping resumes after…");
                        break;
                    case Waiting { Kind: WaitKind.Pause } waiting:
                        Console.WriteLine($"Waiting {(int)Math.Round(waiting.Length.TotalSeconds)} s…");
                        break;
                }
            });

            var clippedCount = result.Outcomes.Count(o => o.Result.Success);
            Console.WriteLine($"Clipped {clippedCount} of {plan.ToClip.Count}.");
            if (result.StoppedAtLimit)
                Console.WriteLine(
                    $"Stopped: Meijer refused further clips (probably the Clip limit). {result.NotAttempted} coupons were not clipped.");
            return 0;
        });
    }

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
            var result = clip ? await client.ClipAsync(couponId) : await client.UnclipAsync(couponId);
            if (!result.Success)
            {
                Console.Error.WriteLine($"Error: Meijer refused: {result.Message} (code {result.Code})");
                return 1;
            }

            var wallet = new CouponWallet(JsonStore.LoadCoupons(dataPath));
            var title = couponId;
            if (wallet.Find(couponId) is not null)
            {
                title = (clip ? wallet.Clip(couponId) : wallet.Unclip(couponId)).Title;
                Save(dataPath, wallet);
            }
            Console.WriteLine($"{(clip ? "Clipped" : "Unclipped")}: {title}");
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

        public Task<ClipResult> ClipAsync(string couponId, CancellationToken ct = default) => inner.ClipAsync(couponId, ct);
        public Task<ClipResult> UnclipAsync(string couponId, CancellationToken ct = default) => inner.UnclipAsync(couponId, ct);
    }

    private static void Save(string dataPath, CouponWallet wallet) => JsonStore.SaveCoupons(dataPath, wallet.All);

    private const int ProgressTitleWidth = 80;

    // Preview column widths; a row comes to about 120 characters.
    private const int ValueWidth = 10, DepartmentWidth = 24, WhyWidth = 16, CouponWidth = 53;

    private static void PrintPreview(ClipPlan plan, int clipBudget)
    {
        if (plan.ToClip.Count > 0)
        {
            Console.WriteLine($"{"#",2}  {"Value",-ValueWidth}  {"Ends",-5}  {"Department",-DepartmentWidth}  {"Why",-WhyWidth}  Coupon");
            var row = 0;
            foreach (var planned in plan.ToClip)
            {
                var c = planned.Coupon;
                Console.WriteLine(
                    $"{++row,2}  {Cell(c.DescribeDiscount(), ValueWidth)}  {c.ExpiresOn:MM/dd}  " +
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
