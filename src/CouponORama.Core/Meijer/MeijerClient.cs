using CouponORama.Core.Models;

namespace CouponORama.Core.Meijer;

/// <summary>Talks to Meijer's website mPerks API (see docs/adr/0001-use-meijer-website-api.md).</summary>
/// <remarks>Signatures only: the behavior is still to be implemented for issue #6.</remarks>
public sealed class MeijerClient(HttpClient http, MeijerSession session, TimeProvider? time = null)
{
    private readonly HttpClient _http = http;
    private readonly MeijerSession _session = session;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public Task<IReadOnlyList<Coupon>> GetCouponsAsync(CancellationToken ct = default) =>
        throw new NotImplementedException();

    public Task<ClipResult> ClipAsync(string couponId, CancellationToken ct = default) =>
        throw new NotImplementedException();

    public Task<ClipResult> UnclipAsync(string couponId, CancellationToken ct = default) =>
        throw new NotImplementedException();
}
