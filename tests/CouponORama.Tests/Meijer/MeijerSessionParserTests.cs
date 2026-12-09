using CouponORama.Core.Meijer;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerSessionParserTests
{
    [TestMethod]
    public void SignedInSessionBody_Read_ReturnsStoreId()
    {
        const string json = """{"session":{"expires":"2026-12-16T00:00:00Z"},"user":{"storeId":147,"firstName":"Pat"}}""";

        var found = MeijerSessionParser.TryReadStoreId(json, out var storeId);

        Assert.IsTrue(found);
        Assert.AreEqual(147, storeId);
    }

    [TestMethod]
    [DataRow("null", DisplayName = "null")]
    [DataRow("{}", DisplayName = "empty object")]
    [DataRow("", DisplayName = "empty body")]
    [DataRow("   ", DisplayName = "whitespace")]
    [DataRow("""{"session":null,"user":null}""", DisplayName = "null user")]
    [DataRow("""{"user":{}}""", DisplayName = "user without storeId")]
    [DataRow("""{"user":{"storeId":"147"}}""", DisplayName = "storeId as string")]
    [DataRow("<html>Unauthorized</html>", DisplayName = "not JSON")]
    public void LoggedOutBody_Read_ReturnsFalse(string json)
    {
        Assert.IsFalse(MeijerSessionParser.TryReadStoreId(json, out _));
    }

    [TestMethod]
    public void ApiRequestWithKeyHeader_Read_ReturnsKey()
    {
        var headers = new Dictionary<string, string> { ["ocp-apim-subscription-key"] = "abc123", ["accept"] = "*/*" };

        var found = MeijerSessionParser.TryReadSubscriptionKey("https://api.meijer.com/bff/proxy/offers?x=1", headers, out var key);

        Assert.IsTrue(found);
        Assert.AreEqual("abc123", key);
    }

    [TestMethod]
    [DataRow("https://www.meijer.com/api/thing", "abc123", DisplayName = "website host")]
    [DataRow("https://api.meijer.com.evil.example/x", "abc123", DisplayName = "look-alike host")]
    [DataRow("https://api.meijer.com/x", "", DisplayName = "empty key")]
    [DataRow("https://api.meijer.com/x", "   ", DisplayName = "blank key")]
    [DataRow("not a url", "abc123", DisplayName = "not a URL")]
    public void RequestWithoutUsableKey_Read_ReturnsFalse(string url, string headerValue)
    {
        var headers = new Dictionary<string, string> { ["ocp-apim-subscription-key"] = headerValue };

        Assert.IsFalse(MeijerSessionParser.TryReadSubscriptionKey(url, headers, out _));
    }

    [TestMethod]
    public void ApiRequestWithoutKeyHeader_Read_ReturnsFalse()
    {
        Assert.IsFalse(MeijerSessionParser.TryReadSubscriptionKey("https://api.meijer.com/x", new Dictionary<string, string>(), out _));
    }
}
