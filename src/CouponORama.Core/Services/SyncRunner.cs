using System.Runtime.ExceptionServices;
using System.Text.Json;
using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Rules;
using CouponORama.Core.Sync;

namespace CouponORama.Core.Services;

/// <summary>Where Coupons come from and get clipped: the mPerks account (see <see cref="MeijerClient"/>).</summary>
public interface ICouponSource
{
    Task<IReadOnlyList<Coupon>> GetCouponsAsync(CancellationToken ct = default);
    Task<ClipResult> ClipAsync(string couponId, CancellationToken ct = default);
    Task<ClipResult> UnclipAsync(string couponId, CancellationToken ct = default);
}

/// <summary>The owner's mPerks account. Past purchases and Receipts are read here.</summary>
public interface IPurchaseSource
{
    Task<IReadOnlyList<PastPurchase>> GetPastPurchasesAsync(CancellationToken ct = default);
}

/// <summary>The owner's digital Receipts. Ids are opaque and identify the customer: never log or show them.</summary>
public interface IReceiptSource
{
    Task<IReadOnlyList<string>> ListReceiptIdsAsync(DateOnly since, CancellationToken ct = default);
    Task<Receipt> GetReceiptAsync(string id, CancellationToken ct = default);
}

/// <summary>Meijer's product names.</summary>
public interface IProductSource
{
    /// <summary>Full names for UPCs. UPCs Meijer doesn't know are left out of the result.</summary>
    Task<IReadOnlyList<PastPurchase>> LookUpProductsAsync(IReadOnlyList<string> upcs, CancellationToken ct = default);
}

public interface IMperksAccount : ICouponSource, IPurchaseSource, IReceiptSource, IProductSource { }

public sealed record ClipOutcome(PlannedClip Planned, ClipResult Result);

public sealed record ClipRunResult(
    IReadOnlyList<ClipOutcome> Outcomes,
    int NotAttempted,          // planned Coupons never tried because we stopped early
    bool StoppedAtLimit,
    bool Stopped = false);    // the owner asked to stop and we did, after the Clip in flight

public sealed class SyncRunner(ICouponSource source, ClipPacing pacing, SyncEnvironment env)
{
    /// <summary>This many refusals in a row are taken to mean the Clip limit was reached.</summary>
    private const int RefusalsInARowForLimit = 3;

    /// <summary>This many failed requests in a row (network down, timeouts, bad responses) stop the run with the last error.</summary>
    private const int FailuresInARowToGiveUp = 3;

    /// <summary>Clips the plan's Coupons in order, best first.</summary>
    public async Task<ClipRunResult> ClipAsync(ClipPlan plan, Action<ClipOutcome>? onEach = null,
        CancellationToken ct = default, Action<ClipWait>? onWait = null)
    {
        var outcomes = new List<ClipOutcome>();
        var refusalsInARow = 0;
        var failuresInARow = 0;
        var stretchStart = env.Time.GetUtcNow();
        ClipRunResult Stop() => new(outcomes, plan.ToClip.Count - outcomes.Count, StoppedAtLimit: false, Stopped: true);

        foreach (var planned in plan.ToClip)
        {
            if (ct.IsCancellationRequested) return Stop();
            if (outcomes.Count > 0)
            {
                var wait = env.Time.GetUtcNow() - stretchStart >= pacing.ClipTimeBeforeBreak
                    ? new ClipWait(WaitKind.Break, pacing.Break)
                    : new ClipWait(WaitKind.Pause, pacing.Pause(env.Random()));
                onWait?.Invoke(wait);
                try
                {
                    await env.Delay(wait.Length, ct);
                }
                catch (OperationCanceledException)
                {
                    return Stop();
                }
                if (ct.IsCancellationRequested) return Stop();
                if (wait.Kind == WaitKind.Break) stretchStart = env.Time.GetUtcNow();
            }
            var (result, failure) = await TryClipAsync(planned.Coupon.Id);
            var outcome = new ClipOutcome(planned, result);
            outcomes.Add(outcome);
            onEach?.Invoke(outcome);
            if (failure is not null)
            {
                // A failed request says nothing about the Clip limit; only Meijer's own refusals do.
                failuresInARow++;
                refusalsInARow = 0;
                if (failuresInARow >= FailuresInARowToGiveUp) ExceptionDispatchInfo.Throw(failure);
                continue;
            }
            failuresInARow = 0;
            refusalsInARow = result.Success ? 0 : refusalsInARow + 1;
            if (refusalsInARow >= RefusalsInARowForLimit)
                return new ClipRunResult(outcomes, plan.ToClip.Count - outcomes.Count, true);
        }
        // (a cancel during the last Clip leaves nothing to skip, so the run counts as complete)
        return new ClipRunResult(outcomes, 0, false);
    }

    /// <summary>A failure on one Coupon is a refusal (code -1), except an expired sign-in.
    /// The request is never cancelled: a Clip already sent to Meijer always finishes.</summary>
    private async Task<(ClipResult Result, Exception? Failure)> TryClipAsync(string couponId)
    {
        try
        {
            return (await source.ClipAsync(couponId, CancellationToken.None), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or OperationCanceledException or JsonException)
        {
            return (new ClipResult(false, -1, ex.Message), ex);   // the request itself failed
        }
        catch (Exception ex) when (ex is not MeijerAuthException)
        {
            return (new ClipResult(false, -1, ex.Message), null);   // Meijer answered with an error: a refusal
        }
    }
}
