using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Services;

namespace CouponORama.Tests.Sync;

public sealed class FakeMperksAccount : IMperksAccount
{
    public List<Coupon> Coupons { get; } = [];
    /// <summary>Per coupon id: the result to return. Missing id → success.</summary>
    public Dictionary<string, ClipResult> ClipResults { get; } = [];
    /// <summary>Per coupon id: an exception to throw instead.</summary>
    public Dictionary<string, Exception> ClipErrors { get; } = [];
    public List<PastPurchase> PastPurchases { get; } = [];
    public Exception? PastPurchasesError { get; set; }
    public List<string> Clipped { get; } = [];
    /// <summary>Every call in order, e.g. "GetCoupons", "Clip 1".</summary>
    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<Coupon>> GetCouponsAsync(CancellationToken ct = default)
    { Calls.Add("GetCoupons"); return Task.FromResult<IReadOnlyList<Coupon>>(Coupons.ToList()); }

    public Task<IReadOnlyList<PastPurchase>> GetPastPurchasesAsync(CancellationToken ct = default)
    {
        Calls.Add("GetPastPurchases");
        if (PastPurchasesError is not null) return Task.FromException<IReadOnlyList<PastPurchase>>(PastPurchasesError);
        return Task.FromResult<IReadOnlyList<PastPurchase>>(PastPurchases.ToList());
    }

    public Task<ClipResult> ClipAsync(string id, CancellationToken ct = default)
    {
        Calls.Add($"Clip {id}");
        if (ClipErrors.TryGetValue(id, out var ex)) return Task.FromException<ClipResult>(ex);
        Clipped.Add(id);
        return Task.FromResult(ClipResults.GetValueOrDefault(id) ?? new ClipResult(true, 0, "Clipped"));
    }

    public Task<ClipResult> UnclipAsync(string id, CancellationToken ct = default)
    { Calls.Add($"Unclip {id}"); return Task.FromResult(new ClipResult(true, 0, "Unclipped")); }
}
