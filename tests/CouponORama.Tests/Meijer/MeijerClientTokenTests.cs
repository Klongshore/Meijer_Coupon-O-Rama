using System.Net;
using CouponORama.Core.Meijer;
using Moq;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerClientTokenTests
{
    private const string ExpiredMessage = "Your Meijer sign-in has expired. Run \"coupon-o-rama login\".";

    private static readonly string ClipOk = """{"code":0,"result":"Success","clipTimeStamp":"2026-10-19T16:19:18.8171203Z","value":0.0,"rewardType":0}""";

    private static Mock<TimeProvider> ClockAt(Func<DateTimeOffset> now)
    {
        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(now);
        return clock;
    }

    private static MeijerApiFake ListAndClipFake(params string[] tokens)
    {
        var fake = new MeijerApiFake()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(1, 1))
            .RespondJson(MeijerApiFake.ClipPath, ClipOk);
        foreach (var token in tokens) fake.WithToken(token);
        return fake;
    }

    // ---- Caching ----

    [TestMethod]
    public async Task FreshToken_ListThenClip_RequestsTokenOnce()
    {
        var fake = ListAndClipFake("token-1");
        var client = fake.CreateClient(ClockAt(() => MeijerApiFake.TokenExpiresAt.AddHours(-23)).Object);

        await client.GetCouponsAsync();
        await client.ClipAsync("1");

        Assert.AreEqual(1, fake.To(MeijerApiFake.TokenPath).Count());
        Assert.AreEqual("Bearer token-1", fake.To(MeijerApiFake.ClipPath).Single().Header("Authorization"));
    }

    [TestMethod]
    public async Task TokenMoreThanFiveMinutesFromExpiry_SecondCall_ReusesCachedToken()
    {
        var now = MeijerApiFake.TokenExpiresAt.AddHours(-23);
        var fake = ListAndClipFake("token-1", "token-2");
        var client = fake.CreateClient(ClockAt(() => now).Object);

        await client.GetCouponsAsync();
        now = MeijerApiFake.TokenExpiresAt.AddMinutes(-6);
        await client.ClipAsync("1");

        Assert.AreEqual(1, fake.To(MeijerApiFake.TokenPath).Count());
    }

    [TestMethod]
    public async Task TokenWithinFiveMinutesOfExpiry_SecondCall_FetchesNewToken()
    {
        var now = MeijerApiFake.TokenExpiresAt.AddHours(-23);
        var fake = ListAndClipFake("token-1", "token-2");
        var client = fake.CreateClient(ClockAt(() => now).Object);

        await client.GetCouponsAsync();
        now = MeijerApiFake.TokenExpiresAt.AddMinutes(-4);
        await client.ClipAsync("1");

        Assert.AreEqual(2, fake.To(MeijerApiFake.TokenPath).Count());
        Assert.AreEqual("Bearer token-2", fake.To(MeijerApiFake.ClipPath).Single().Header("Authorization"));
    }

    [TestMethod]
    public async Task TokenPastExpiry_SecondCall_FetchesNewToken()
    {
        var now = MeijerApiFake.TokenExpiresAt.AddHours(-23);
        var fake = ListAndClipFake("token-1", "token-2");
        var client = fake.CreateClient(ClockAt(() => now).Object);

        await client.GetCouponsAsync();
        now = MeijerApiFake.TokenExpiresAt.AddHours(1);
        await client.ClipAsync("1");

        Assert.AreEqual(2, fake.To(MeijerApiFake.TokenPath).Count());
    }

    // ---- Expired website session ----

    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized)]
    [DataRow(HttpStatusCode.Forbidden)]
    public async Task TokenEndpointRejectsSession_CouponsFetched_ThrowsAuthExceptionAskingToLogIn(HttpStatusCode status)
    {
        var fake = new MeijerApiFake().Respond(MeijerApiFake.TokenPath, status, "");

        var ex = await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => fake.CreateClient().GetCouponsAsync());

        Assert.AreEqual(ExpiredMessage, ex.Message);
    }

    [TestMethod]
    public async Task TokenResponseWithoutAccessToken_CouponsFetched_ThrowsAuthExceptionAskingToLogIn()
    {
        var fake = new MeijerApiFake().RespondJson(MeijerApiFake.TokenPath, """{"scopes":[]}""");

        var ex = await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => fake.CreateClient().GetCouponsAsync());

        Assert.AreEqual(ExpiredMessage, ex.Message);
    }

    // ---- 401 from api.meijer.com ----

    [TestMethod]
    public async Task ApiRejectsTokenOnce_CouponsFetched_RetriesWithFreshTokenAndSucceeds()
    {
        var fake = new MeijerApiFake().WithToken("token-1").WithToken("token-2")
            .Respond(MeijerApiFake.OffersPath, HttpStatusCode.Unauthorized, "")
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(1, 1));

        var coupons = await fake.CreateClient().GetCouponsAsync();

        Assert.HasCount(1, coupons);
        var lists = fake.To(MeijerApiFake.OffersPath).ToList();
        Assert.HasCount(2, lists);
        Assert.AreEqual("Bearer token-2", lists[1].Header("Authorization"));
        Assert.AreEqual(2, fake.To(MeijerApiFake.TokenPath).Count());
    }

    [TestMethod]
    public async Task ApiRejectsTokenTwice_CouponsFetched_ThrowsAuthExceptionAfterOneRetry()
    {
        var fake = new MeijerApiFake().WithToken("token-1").WithToken("token-2")
            .Respond(MeijerApiFake.OffersPath, HttpStatusCode.Unauthorized, "");

        await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => fake.CreateClient().GetCouponsAsync());

        Assert.AreEqual(2, fake.To(MeijerApiFake.OffersPath).Count());
    }
}
