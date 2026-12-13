using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Rules;
using CouponORama.Core.Savings;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Sync;

/// <summary>Clock, randomness and waiting, so tests can fake them.</summary>
public sealed record SyncEnvironment(TimeProvider Time, Func<double> Random, Func<TimeSpan, CancellationToken, Task> Delay)
{
    public static SyncEnvironment Real { get; } = new(TimeProvider.System, System.Random.Shared.NextDouble, Task.Delay);
    public DateOnly Today => DateOnly.FromDateTime(Time.GetLocalNow().DateTime);
}

public sealed class ClipRulesMissingException(string path) : Exception($"No clip rules found at {path}.")
{
    public string Path { get; } = path;
}

/// <summary>What a Sync found, ready to show as a Preview before anything is clipped.</summary>
public sealed record SyncPreparation(
    IReadOnlyList<Coupon> Coupons,        // as fetched from the mPerks account
    ClipPlan Plan,
    IReadOnlyList<string> Warnings,       // problems the Sync carried on past
    ClipSettings Settings,
    int ClippedOnAccount,                 // clipped, unexpired Coupons on the account (what the Clip budget counts)
    IReadOnlyList<PastPurchase> PastPurchases,    // empty when Buy Again couldn't be read
    ReceiptCheck ReceiptCheck);

/// <summary>What reading Receipts at the start of a Sync found.</summary>
public sealed record ReceiptCheck(int NewReceipts, decimal MperksSavings);

public abstract record SyncEvent;
public sealed record CouponClipped(Coupon Coupon) : SyncEvent;
public sealed record ClipRefused(Coupon Coupon, ClipResult Result) : SyncEvent;
public sealed record Waiting(WaitKind Kind, TimeSpan Length) : SyncEvent;

/// <summary>Everything a Sync does except printing and asking.</summary>
public sealed class SyncWorkflow(IMperksAccount account, DataFiles files, SyncEnvironment env)
{
    private const int ReceiptWindowDays = 45;

    public async Task<SyncPreparation> PrepareAsync(CancellationToken ct = default)
    {
        var rules = ClipRulesStore.Load(files.Rules) ?? throw new ClipRulesMissingException(files.Rules);
        var settings = ClipSettingsStore.Load(files.Settings);
        var warnings = new List<string>();
        var receiptCheck = await ReadReceiptsAsync(settings, warnings, ct);

        var coupons = await account.GetCouponsAsync(ct);
        JsonStore.SaveCoupons(files.Coupons, coupons);

        await env.Delay(ClipPacing.From(settings).Pause(env.Random()), ct);
        IReadOnlyList<PastPurchase> pastPurchases;
        try
        {
            pastPurchases = await account.GetPastPurchasesAsync(ct);
        }
        catch (Exception ex) when (ex is MeijerApiException or HttpRequestException)
        {
            warnings.Add($"Couldn't read your past purchases ({ex.Message}); ranking by Clip rules only.");
            pastPurchases = [];
        }

        var plan = ClipPlanner.Plan(coupons, rules, env.Today, settings.ClipBudget, pastPurchases);
        return new SyncPreparation(coupons, plan, warnings, settings, ClipPlanner.ClippedOnAccount(coupons, env.Today), pastPurchases, receiptCheck);
    }

    /// <summary>Reads each new Receipt from the last 45 days once, recording its mPerks savings.</summary>
    private async Task<ReceiptCheck> ReadReceiptsAsync(ClipSettings settings, List<string> warnings, CancellationToken ct)
    {
        var count = 0;
        var total = 0m;
        try
        {
            var existing = ReceiptLogStore.Load(files.Receipts);
            var known = existing.Select(r => r.ReceiptId).ToHashSet(StringComparer.Ordinal);
            var alreadyMatched = existing.SelectMany(r => r.ProbableCouponIds).ToHashSet(StringComparer.Ordinal);
            var newIds = (await account.ListReceiptIdsAsync(env.Today.AddDays(-ReceiptWindowDays), ct))
                .Where(id => !known.Contains(id))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();

            var fetched = new List<Receipt>();
            try
            {
                foreach (var id in newIds)
                {
                    if (fetched.Count > 0) await env.Delay(ClipPacing.From(settings).Pause(env.Random()), ct);
                    fetched.Add(await account.GetReceiptAsync(id, ct));
                }
            }
            finally
            {
                // Keep what was read even if a later Receipt fails, so each is read only once.
                var clipLog = fetched.Count > 0 ? ClipLogStore.Load(files.ClipLog) : [];
                foreach (var receipt in fetched.OrderBy(r => r.Date).ThenBy(r => r.Id, StringComparer.Ordinal))
                {
                    var sum = receipt.MperksSavings.Sum();
                    var probable = RedemptionMatcher.Match(receipt, clipLog, alreadyMatched).OfType<string>().ToList();
                    ReceiptLogStore.Append(files.Receipts,
                        new ReceiptRecord(receipt.Id, receipt.Date, receipt.StoreNumber, sum, receipt.MperksSavings, probable));
                    count++;
                    total += sum;
                }
            }
        }
        catch (Exception ex) when (ex is MeijerApiException or HttpRequestException)
        {
            warnings.Add($"Couldn't read your receipts ({ex.Message}); savings may be incomplete.");
        }
        return new ReceiptCheck(count, total);
    }

    public async Task<ClipRunResult> ClipAsync(SyncPreparation preparation, Action<SyncEvent>? onEvent = null, CancellationToken ct = default)
    {
        var wallet = new CouponWallet(preparation.Coupons);
        try
        {
            return await new SyncRunner(account, ClipPacing.From(preparation.Settings), env).ClipAsync(preparation.Plan, outcome =>
            {
                var coupon = outcome.Planned.Coupon;
                if (outcome.Result.Success)
                {
                    wallet.Clip(coupon.Id);
                    ClipLogStore.Append(files.ClipLog, ClipLogStore.EntryFor(coupon, env.Time.GetLocalNow(), "sync"));
                    onEvent?.Invoke(new CouponClipped(coupon));
                }
                else
                {
                    onEvent?.Invoke(new ClipRefused(coupon, outcome.Result));
                }
            }, ct, wait => onEvent?.Invoke(new Waiting(wait.Kind, wait.Length)));
        }
        finally
        {
            JsonStore.SaveCoupons(files.Coupons, wallet.All);
        }
    }
}
