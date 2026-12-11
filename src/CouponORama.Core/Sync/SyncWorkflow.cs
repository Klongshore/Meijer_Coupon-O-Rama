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
    IReadOnlyList<string> Warnings,       // empty for now; later tickets add to it
    ClipSettings Settings,
    int ClippedOnAccount);                // clipped, unexpired Coupons on the account (what the Clip budget counts)

public abstract record SyncEvent;
public sealed record CouponClipped(Coupon Coupon) : SyncEvent;
public sealed record ClipRefused(Coupon Coupon, ClipResult Result) : SyncEvent;
public sealed record Waiting(WaitKind Kind, TimeSpan Length) : SyncEvent;

/// <summary>Everything a Sync does except printing and asking.</summary>
public sealed class SyncWorkflow(IMperksAccount account, DataFiles files, SyncEnvironment env)
{
    public async Task<SyncPreparation> PrepareAsync(CancellationToken ct = default)
    {
        var rules = ClipRulesStore.Load(files.Rules) ?? throw new ClipRulesMissingException(files.Rules);
        var settings = ClipSettingsStore.Load(files.Settings);
        var coupons = await account.GetCouponsAsync(ct);
        JsonStore.SaveCoupons(files.Coupons, coupons);
        var plan = ClipPlanner.Plan(coupons, rules, env.Today, settings.ClipBudget);
        return new SyncPreparation(coupons, plan, [], settings, ClipPlanner.ClippedOnAccount(coupons, env.Today));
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
