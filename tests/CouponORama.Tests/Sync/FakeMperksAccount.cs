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
    public Dictionary<string, Receipt> Receipts { get; } = [];
    public Exception? ReceiptsError { get; set; }
    /// <summary>UPC → full product name. Missing UPC → Meijer doesn't know it.</summary>
    public Dictionary<string, string> Products { get; } = [];
    public Exception? ProductsError { get; set; }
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

    public Task<IReadOnlyList<string>> ListReceiptIdsAsync(DateOnly since, CancellationToken ct = default)
    {
        Calls.Add($"ListReceipts {since:yyyy-MM-dd}");
        if (ReceiptsError is not null) return Task.FromException<IReadOnlyList<string>>(ReceiptsError);
        return Task.FromResult<IReadOnlyList<string>>(Receipts.Values.Where(r => r.Date >= since).Select(r => r.Id).ToList());
    }

    public Task<Receipt> GetReceiptAsync(string id, CancellationToken ct = default)
    { Calls.Add($"GetReceipt {id}"); return Task.FromResult(Receipts[id]); }

    public Task<IReadOnlyList<PastPurchase>> LookUpProductsAsync(IReadOnlyList<string> upcs, CancellationToken ct = default)
    {
        Calls.Add($"LookUp {string.Join(",", upcs)}");
        if (ProductsError is not null) return Task.FromException<IReadOnlyList<PastPurchase>>(ProductsError);
        return Task.FromResult<IReadOnlyList<PastPurchase>>(
            upcs.Where(Products.ContainsKey).Select(upc => new PastPurchase(Products[upc], upc)).ToList());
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
