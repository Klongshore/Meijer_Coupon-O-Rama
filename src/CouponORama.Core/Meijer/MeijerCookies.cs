namespace CouponORama.Core.Meijer;

/// <summary>Decides which browser cookies belong to the Meijer website session.</summary>
public static class MeijerCookies
{
    /// <summary>
    /// True for <c>meijer.com</c> and its subdomains, with or without a leading dot.
    /// Look-alike domains such as <c>notmeijer.com</c> are not Meijer's.
    /// </summary>
    public static bool IsMeijerDomain(string domain)
    {
        var host = domain.TrimStart('.');
        return host.Equals("meijer.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".meijer.com", StringComparison.OrdinalIgnoreCase);
    }
}
