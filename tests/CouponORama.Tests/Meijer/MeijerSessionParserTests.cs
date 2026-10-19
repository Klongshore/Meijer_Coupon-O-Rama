using CouponORama.Core.Meijer;

namespace CouponORama.Tests.Meijer;

/// <summary>Reading the store id out of the website's get-session response, which says whether login finished.</summary>
[TestClass]
public class MeijerSessionParserTests
{
    [TestMethod]
    public void SignedInBody_StoreIdRead_ReturnsTrueWithTheStoreId()
    {
        const string body = """{"session":{"expires":"2026-10-26T00:00:00Z"},"user":{"storeId":147,"name":"Owner"}}""";

        var found = MeijerSessionParser.TryReadStoreId(body, out var storeId);

        Assert.IsTrue(found);
        Assert.AreEqual(147, storeId);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("""{"session":{}}""")]
    [DataRow("""{"user":null}""")]
    [DataRow("""{"user":{}}""")]
    [DataRow("""{"user":{"storeId":null}}""")]
    [DataRow("""{"user":{"storeId":"147"}}""")]
    [DataRow("""{"user":{"storeId":14.5}}""")]
    [DataRow("not json at all")]
    [DataRow("""{"user":{"storeId":147""")]
    public void LoggedOutBody_StoreIdRead_ReturnsFalse(string body)
    {
        Assert.IsFalse(MeijerSessionParser.TryReadStoreId(body, out _));
    }

    [TestMethod]
    public void LoggedOutBody_StoreIdRead_StoreIdIsZero()
    {
        MeijerSessionParser.TryReadStoreId("{}", out var storeId);

        Assert.AreEqual(0, storeId);
    }
}
