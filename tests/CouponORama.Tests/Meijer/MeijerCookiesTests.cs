using CouponORama.Core.Meijer;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerCookiesTests
{
    [TestMethod]
    [DataRow("meijer.com")]
    [DataRow(".meijer.com")]
    [DataRow("www.meijer.com")]
    [DataRow(".www.meijer.com")]
    [DataRow("api.meijer.com")]
    [DataRow("WWW.Meijer.COM")]
    public void MeijerDomain_Checked_IsKept(string domain)
    {
        Assert.IsTrue(MeijerCookies.IsMeijerDomain(domain));
    }

    [TestMethod]
    [DataRow("okta.com")]
    [DataRow("login.okta.com")]
    [DataRow(".google.com")]
    [DataRow("notmeijer.com")]
    [DataRow("meijer.com.evil.example")]
    [DataRow("")]
    public void OtherDomain_Checked_IsDropped(string domain)
    {
        Assert.IsFalse(MeijerCookies.IsMeijerDomain(domain));
    }
}
