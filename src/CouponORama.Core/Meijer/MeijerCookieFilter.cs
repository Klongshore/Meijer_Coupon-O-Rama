namespace CouponORama.Core.Meijer;

/// <summary>Keeps only Meijer's own cookies from everything the browser holds.</summary>
public static class MeijerCookieFilter
{
    public static IReadOnlyList<SessionCookie> KeepMeijerCookies(IEnumerable<SessionCookie> cookies) =>
        cookies.Where(IsMeijerCookie).ToList();

    private static bool IsMeijerCookie(SessionCookie cookie)
    {
        var domain = cookie.Domain.TrimStart('.');
        return domain.Equals("meijer.com", StringComparison.OrdinalIgnoreCase)
            || domain.EndsWith(".meijer.com", StringComparison.OrdinalIgnoreCase);
    }
}
