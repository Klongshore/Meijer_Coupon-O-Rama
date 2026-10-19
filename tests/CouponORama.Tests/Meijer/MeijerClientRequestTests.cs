namespace CouponORama.Tests.Meijer;

/// <summary>
/// What goes on the wire. These read or set the process-wide MEIJER_APIM_KEY variable,
/// so they never run alongside other tests.
/// </summary>
[TestClass]
[DoNotParallelize]
public class MeijerClientRequestTests
{
    private const string ApimKeyVariable = "MEIJER_APIM_KEY";

    private static async Task<MeijerApiFake> FetchWithApimKey(string? apimKey)
    {
        var original = Environment.GetEnvironmentVariable(ApimKeyVariable);
        try
        {
            Environment.SetEnvironmentVariable(ApimKeyVariable, apimKey);
            var fake = new MeijerApiFake().WithToken("token-1")
                .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(1, 1));
            await fake.CreateClient().GetCouponsAsync();
            return fake;
        }
        finally
        {
            Environment.SetEnvironmentVariable(ApimKeyVariable, original);
        }
    }

    [TestMethod]
    public async Task NoKeyOverride_CouponsFetched_ListRequestCarriesSessionKeyAndBearerToken()
    {
        var list = (await FetchWithApimKey(null)).To(MeijerApiFake.OffersPath).Single();

        Assert.AreEqual(HttpMethod.Post, list.Method);
        Assert.AreEqual("https://api.meijer.com/loyalty/mperks/api/offers", list.Uri.GetLeftPart(UriPartial.Path));
        Assert.AreEqual("test-key", list.Header("Ocp-Apim-Subscription-Key"));
        Assert.AreEqual("Bearer token-1", list.Header("Authorization"));
    }

    [TestMethod]
    public async Task ListRequest_Sent_UsesOffersVendorTypeAsContentTypeAndAccept()
    {
        var list = (await FetchWithApimKey(null)).To(MeijerApiFake.OffersPath).Single();

        StringAssert.StartsWith(list.Header("Content-Type"), MeijerApiFake.OffersType);
        StringAssert.Contains(list.Header("Accept"), MeijerApiFake.OffersType);
    }

    [TestMethod]
    public async Task SessionCookies_ListRequestSent_CarriesNoCookieHeader()
    {
        var list = (await FetchWithApimKey(null)).To(MeijerApiFake.OffersPath).Single();

        Assert.IsNull(list.Header("Cookie"));
    }

    [TestMethod]
    public async Task SessionCookies_TokenRequestSent_CarriesOnlyMeijerCookies()
    {
        var token = (await FetchWithApimKey(null)).To(MeijerApiFake.TokenPath).Single();

        Assert.AreEqual(HttpMethod.Post, token.Method);
        Assert.AreEqual("https://www.meijer.com/api/auth/get-access-token", token.Uri.GetLeftPart(UriPartial.Path));
        Assert.AreEqual("session=abc; okta=xyz", token.Header("Cookie"));
    }

    [TestMethod]
    public async Task TokenRequest_Sent_AsksForOktaProviderAsJson()
    {
        var token = (await FetchWithApimKey(null)).To(MeijerApiFake.TokenPath).Single();

        StringAssert.StartsWith(token.Header("Content-Type"), "application/json");
        Assert.AreEqual("okta", token.Json.GetProperty("providerId").GetString());
    }

    [TestMethod]
    public async Task AnyRequest_Sent_CarriesMeijerOriginRefererAndBrowserUserAgent()
    {
        var fake = await FetchWithApimKey(null);

        foreach (var request in fake.Requests)
        {
            Assert.AreEqual("https://www.meijer.com", request.Header("Origin"), request.Uri.ToString());
            Assert.AreEqual("https://www.meijer.com/", request.Header("Referer"), request.Uri.ToString());
            StringAssert.Contains(request.Header("User-Agent"), "Mozilla/5.0");
        }
    }

    [TestMethod]
    public async Task KeyOverrideSet_CouponsFetched_OverrideKeyIsSent()
    {
        var list = (await FetchWithApimKey("override-key")).To(MeijerApiFake.OffersPath).Single();

        Assert.AreEqual("override-key", list.Header("Ocp-Apim-Subscription-Key"));
    }

    [TestMethod]
    public async Task KeyOverrideBlank_CouponsFetched_SessionKeyIsSent()
    {
        var list = (await FetchWithApimKey("   ")).To(MeijerApiFake.OffersPath).Single();

        Assert.AreEqual("test-key", list.Header("Ocp-Apim-Subscription-Key"));
    }
}
