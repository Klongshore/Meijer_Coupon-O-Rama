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

public sealed record ClipResult(bool Success, int Code, string Message);

public sealed class MeijerAuthException(string message) : Exception(message);

public sealed class MeijerApiException(string message) : Exception(message);
