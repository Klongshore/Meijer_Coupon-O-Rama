using System.Net;
using System.Text.Json;
using CouponORama.Core.Meijer;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerClientPurchasesTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static MeijerApiFake FakeWithFixtures() => new MeijerApiFake().WithToken()
        .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.OK, Fixture("buy-again-page.txt"))
        .RespondJson(MeijerApiFake.GraphQlPath, Fixture("buy-again-products.json"));

    private static string Products(IEnumerable<string> upcs) => JsonSerializer.Serialize(new
    {
        data = new { productsMultiUpc = upcs.Select(u => new { upc = u, productName = $"Brand{u} Thing" }) },
    });

    private static string Page(IEnumerable<string> upcs) =>
        "1:{\"queries\":[{\"queryKey\":[\"recommendationSource\",\"buy-again\",\"c\",\"s\",\"upcs\"],\"state\":{\"data\":{\"upcs\":"
        + JsonSerializer.Serialize(upcs) + "}}}]}\n";

    [TestMethod]
    public async Task FixturePages_PastPurchasesFetched_MapNamesAndUpcs()
    {
        var purchases = await FakeWithFixtures().CreateClient().GetPastPurchasesAsync();

        CollectionAssert.AreEqual(
            new[] { "Sunbeam Giant White Bread, 22 oz.", "Reiter Dairy Milk 2%", "meijer Heavy Whipping Cream", "Chobani Greek Yogurt" },
            purchases.Select(p => p.Name).ToList());
        CollectionAssert.AreEqual(
            new[] { "1110000001", "1110000002", "1110000003", "1110000004" }, purchases.Select(p => p.Upc).ToList());
    }

    [TestMethod]
    public async Task FixturePages_PastPurchasesFetched_RequestsCarryCookiesTokenAndStore()
    {
        var fake = FakeWithFixtures();

        await fake.CreateClient().GetPastPurchasesAsync();

        var page = fake.To(MeijerApiFake.BuyAgainPath).Single();
        Assert.AreEqual(HttpMethod.Get, page.Method);
        Assert.AreEqual("1", page.Header("rsc"));
        Assert.AreEqual("session=abc; okta=xyz", page.Header("Cookie"));

        var graphQl = fake.To(MeijerApiFake.GraphQlPath).Single();
        Assert.AreEqual("Bearer token-1", graphQl.Header("Authorization"));
        Assert.AreEqual("ProductsMultiUpc", graphQl.Json.GetProperty("operationName").GetString());
        var variables = graphQl.Json.GetProperty("variables");
        Assert.AreEqual(147, variables.GetProperty("storeId").GetInt32());
        CollectionAssert.AreEqual(
            new[] { "1110000001", "1110000002", "1110000003", "1110000004" },
            variables.GetProperty("upcs").EnumerateArray().Select(u => u.GetString()).ToList());
    }

    [TestMethod]
    public async Task TwentyFiveUpcs_PastPurchasesFetched_TwoGraphQlCallsOfTwentyThenFive()
    {
        var upcs = Enumerable.Range(1, 25).Select(i => $"u{i:00}").ToList();
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.OK, Page(upcs))
            .RespondJson(MeijerApiFake.GraphQlPath, Products(upcs.Take(20)))
            .RespondJson(MeijerApiFake.GraphQlPath, Products(upcs.Skip(20).Append("u01")));

        var purchases = await fake.CreateClient().GetPastPurchasesAsync();

        var sizes = fake.To(MeijerApiFake.GraphQlPath)
            .Select(r => r.Json.GetProperty("variables").GetProperty("upcs").GetArrayLength()).ToList();
        CollectionAssert.AreEqual(new[] { 20, 5 }, sizes);
        Assert.HasCount(25, purchases);
        Assert.HasCount(25, purchases.Select(p => p.Upc).Distinct().ToList());
    }

    [TestMethod]
    public async Task TwentyFiveUpcs_ProductsLookedUp_TwoGraphQlCallsOfTwentyThenFive()
    {
        var upcs = Enumerable.Range(1, 25).Select(i => $"u{i:00}").ToList();
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.GraphQlPath, Products(upcs.Take(20)))
            .RespondJson(MeijerApiFake.GraphQlPath, Products(upcs.Skip(20)));

        var products = await fake.CreateClient().LookUpProductsAsync(upcs);

        var sizes = fake.To(MeijerApiFake.GraphQlPath)
            .Select(r => r.Json.GetProperty("variables").GetProperty("upcs").GetArrayLength()).ToList();
        CollectionAssert.AreEqual(new[] { 20, 5 }, sizes);
        CollectionAssert.AreEqual(upcs, products.Select(p => p.Upc).ToList());
    }

    [TestMethod]
    public async Task NoUpcs_ProductsLookedUp_MakesNoRequest()
    {
        var fake = new MeijerApiFake().WithToken();

        var products = await fake.CreateClient().LookUpProductsAsync([]);

        Assert.IsEmpty(products);
        Assert.IsEmpty(fake.To(MeijerApiFake.GraphQlPath));
    }

    [TestMethod]
    public async Task PageWithoutUpcsQuery_PastPurchasesFetched_ThrowsApiException()
    {
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.OK, "0:{\"nothing\":true}\n");

        var ex = await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetPastPurchasesAsync());

        Assert.AreEqual("Buy Again page format not recognised.", ex.Message);
    }

    [TestMethod]
    public async Task PageFailsWith500_PastPurchasesFetched_ThrowsApiException()
    {
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.InternalServerError, "oops");

        await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetPastPurchasesAsync());
    }

    [TestMethod]
    public async Task GraphQl401ThenSuccess_PastPurchasesFetched_RetriedOnceWithFreshToken()
    {
        var fake = new MeijerApiFake()
            .RespondJson(MeijerApiFake.TokenPath, MeijerApiFake.TokenJson("token-1", MeijerApiFake.TokenExpiresAt))
            .RespondJson(MeijerApiFake.TokenPath, MeijerApiFake.TokenJson("token-2", MeijerApiFake.TokenExpiresAt))
            .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.OK, Fixture("buy-again-page.txt"))
            .Respond(MeijerApiFake.GraphQlPath, HttpStatusCode.Unauthorized, "")
            .RespondJson(MeijerApiFake.GraphQlPath, Fixture("buy-again-products.json"));

        var purchases = await fake.CreateClient().GetPastPurchasesAsync();

        Assert.HasCount(4, purchases);
        CollectionAssert.AreEqual(
            new[] { "Bearer token-1", "Bearer token-2" },
            fake.To(MeijerApiFake.GraphQlPath).Select(r => r.Header("Authorization")).ToList());
    }

    [TestMethod]
    public async Task GraphQl500_PastPurchasesFetched_ThrowsApiException()
    {
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.OK, Fixture("buy-again-page.txt"))
            .Respond(MeijerApiFake.GraphQlPath, HttpStatusCode.InternalServerError, "oops");

        await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetPastPurchasesAsync());
    }

    [TestMethod]
    public async Task GraphQlBodyWithErrors_PastPurchasesFetched_ThrowsApiException()
    {
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.BuyAgainPath, HttpStatusCode.OK, Fixture("buy-again-page.txt"))
            .RespondJson(MeijerApiFake.GraphQlPath, """{ "errors": [ { "message": "bad" } ], "data": null }""");

        await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetPastPurchasesAsync());
    }
}
