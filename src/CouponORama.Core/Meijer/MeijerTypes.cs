namespace CouponORama.Core.Meijer;

/// <summary>A signed-in website session for the mPerks account, produced by `login`.</summary>
public sealed record MeijerSession
{
    public required IReadOnlyList<SessionCookie> Cookies { get; init; }
    public required string SubscriptionKey { get; init; }
    public required int StoreId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record SessionCookie(string Name, string Value, string Domain, string Path);

/// <summary>
/// A product the owner has bought, from the Buy Again page. Buy Again has no brand or Department fields (#17).
/// </summary>
public sealed record PastPurchase(string Name, string Upc);

public sealed record ReceiptItem(string? Upc, string Name);

/// <summary>One shopping trip. MperksSavings: one positive amount per "mPerks Offer" line.</summary>
public sealed record Receipt(string Id, DateOnly Date, int StoreNumber,
    IReadOnlyList<ReceiptItem> Items, IReadOnlyList<decimal> MperksSavings);

public sealed record ClipResult(bool Success, int Code, string Message);

public sealed class MeijerAuthException(string message) : Exception(message);

public sealed class MeijerApiException(string message) : Exception(message);
