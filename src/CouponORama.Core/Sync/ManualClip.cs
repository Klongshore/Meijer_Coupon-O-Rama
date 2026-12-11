using CouponORama.Core.Meijer;
using CouponORama.Core.Savings;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Sync;

/// <summary>The outcome of a manual <c>clip</c> or <c>unclip</c>. <c>Title</c> is the Coupon's title, or the id when it is not cached.</summary>
public sealed record ManualClipResult(ClipResult Result, string Title, bool Cached, bool Logged);

/// <summary>Clips or unclips one Coupon by hand, keeps the cache in step, and logs a clip with source "manual".</summary>
public static class ManualClip
{
    public static async Task<ManualClipResult> RunAsync(
        IMperksAccount account, DataFiles files, TimeProvider time, string couponId, bool clip,
        CancellationToken ct = default)
    {
        var result = clip ? await account.ClipAsync(couponId, ct) : await account.UnclipAsync(couponId, ct);
        if (!result.Success) return new ManualClipResult(result, couponId, Cached: false, Logged: false);

        var wallet = new CouponWallet(JsonStore.LoadCoupons(files.Coupons));
        if (wallet.Find(couponId) is null) return new ManualClipResult(result, couponId, Cached: false, Logged: false);

        var updated = clip ? wallet.Clip(couponId) : wallet.Unclip(couponId);
        JsonStore.SaveCoupons(files.Coupons, wallet.All);

        var logged = clip && ClipLogStore.Append(files.ClipLog, ClipLogStore.EntryFor(updated, time.GetLocalNow(), "manual"));
        return new ManualClipResult(result, updated.Title, Cached: true, Logged: logged);
    }
}
