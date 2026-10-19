using CouponORama.Core.Meijer;

namespace CouponORama.Tests.Meijer;

/// <summary>Which of the browser's cookies are kept when login saves the session: only Meijer's own.</summary>
[TestClass]
public class MeijerCookieFilterTests
{
    private static SessionCookie CookieOn(string domain, string name = "c") => new(name, "v", domain, "/");

    private static string[] KeptNames(params SessionCookie[] cookies) =>
        MeijerCookieFilter.KeepMeijerCookies(cookies).Select(c => c.Name).ToArray();

    [TestMethod]
    public void CookieOnBareMeijerDomain_Filtered_IsKept()
    {
        CollectionAssert.AreEqual(new[] { "a" }, KeptNames(CookieOn("meijer.com", "a")));
    }

    [TestMethod]
    public void CookieOnDotPrefixedMeijerDomain_Filtered_IsKept()
    {
        CollectionAssert.AreEqual(new[] { "a" }, KeptNames(CookieOn(".meijer.com", "a")));
    }

    [TestMethod]
    public void CookieOnMeijerSubdomain_Filtered_IsKept()
    {
        CollectionAssert.AreEqual(
            new[] { "www", "api" },
            KeptNames(CookieOn("www.meijer.com", "www"), CookieOn(".api.meijer.com", "api")));
    }

    [TestMethod]
    public void CookieOnOtherDomain_Filtered_IsDropped()
    {
        CollectionAssert.AreEqual(
            Array.Empty<string>(),
            KeptNames(CookieOn(".example.com"), CookieOn("okta.com"), CookieOn(".doubleclick.net")));
    }

    [TestMethod]
    public void CookieDomainWithDifferentCase_Filtered_IsKept()
    {
        CollectionAssert.AreEqual(new[] { "a" }, KeptNames(CookieOn(".WWW.Meijer.COM", "a")));
    }

    [TestMethod]
    public void MixedCookies_Filtered_KeepsOnlyMeijersInTheirOriginalOrder()
    {
        var kept = KeptNames(
            CookieOn(".meijer.com", "first"),
            CookieOn(".example.com", "tracker"),
            CookieOn("www.meijer.com", "second"));

        CollectionAssert.AreEqual(new[] { "first", "second" }, kept);
    }

    [TestMethod]
    public void KeptCookie_Filtered_KeepsNameValueDomainAndPath()
    {
        var original = new SessionCookie("session", "abc", ".meijer.com", "/shopping");

        var kept = MeijerCookieFilter.KeepMeijerCookies([original]).Single();

        Assert.AreEqual(original, kept);
    }

    [TestMethod]
    public void NoCookies_Filtered_ReturnsNothing()
    {
        Assert.IsEmpty(MeijerCookieFilter.KeepMeijerCookies([]));
    }
}
