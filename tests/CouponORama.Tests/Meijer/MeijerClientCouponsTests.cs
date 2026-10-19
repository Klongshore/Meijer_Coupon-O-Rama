using System.Net;
using CouponORama.Core.Meijer;
using CouponORama.Core.Models;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerClientCouponsTests
{
    private static async Task<IReadOnlyList<Coupon>> FetchFixture()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.FixtureOffersPage())
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(407));
        return await fake.CreateClient().GetCouponsAsync();
    }

    // ---- Mapping, from the real-data fixture ----

    [TestMethod]
    public async Task FixturePage_CouponsFetched_BogoOfferIsExcluded()
    {
        var coupons = await FetchFixture();

        CollectionAssert.AreEqual(
            new[] { "1216906552", "1216899048", "1116797652" }, coupons.Select(c => c.Id).ToList());
    }

    [TestMethod]
    public async Task FixturePage_CouponsFetched_TideCouponMapsFieldByField()
    {
        var tide = (await FetchFixture()).Single(c => c.Id == "1216906552");

        Assert.AreEqual("$3.00 off 1", tide.Title);
        StringAssert.StartsWith(tide.Description, "Tide Liquid Laundry Detergent");
        CollectionAssert.AreEqual(new[] { "In Ad", "Paper, Laundry, Cleaning" }, tide.Departments.ToList());
        Assert.AreEqual(DiscountType.AmountOff, tide.DiscountType);
        Assert.AreEqual(3m, tide.Value);
        Assert.IsTrue(tide.Manufacturer);
        Assert.AreEqual(new DateOnly(2026, 10, 14), tide.StartsOn);
        Assert.AreEqual(new DateOnly(2026, 10, 27), tide.ExpiresOn);
        Assert.IsFalse(tide.Clipped);
        Assert.IsTrue(tide.Clippable);
        Assert.IsFalse(tide.Hidden);
    }

    [TestMethod]
    public async Task FixturePage_CouponsFetched_RazorCouponIsThirtyPercentOff()
    {
        var razor = (await FetchFixture()).Single(c => c.Id == "1216899048");

        Assert.AreEqual(DiscountType.PercentOff, razor.DiscountType);
        Assert.AreEqual(30m, razor.Value);
    }

    [TestMethod]
    public async Task FixturePage_CouponsFetched_FruitCouponIsClippedUnclippableWithDistinctDepartments()
    {
        var fruit = (await FetchFixture()).Single(c => c.Id == "1116797652");

        Assert.IsTrue(fruit.Clipped);
        Assert.IsFalse(fruit.Clippable);
        CollectionAssert.AreEqual(new[] { "Special Offers", "Produce" }, fruit.Departments.ToList());
        Assert.AreEqual(2.5m, fruit.Value);
    }

    // ---- Paging ----

    [TestMethod]
    public async Task TwoPagesCoveringCouponCount_CouponsFetched_StopsAfterSecondPage()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(3, 1, 2))
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(3, 3))
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(3, 4));

        var coupons = await fake.CreateClient().GetCouponsAsync();

        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, coupons.Select(c => c.Id).ToList());
        CollectionAssert.AreEqual(
            new[] { 1, 2 }, fake.To(MeijerApiFake.OffersPath).Select(r => r.Json.GetProperty("currentPage").GetInt32()).ToList());
    }

    [TestMethod]
    public async Task SecondPageEmpty_CouponsFetched_StopsWithFirstPageCoupons()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(10, 1, 2))
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(10))
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(10, 3));

        var coupons = await fake.CreateClient().GetCouponsAsync();

        Assert.HasCount(2, coupons);
        Assert.AreEqual(2, fake.To(MeijerApiFake.OffersPath).Count());
    }

    [TestMethod]
    public async Task ListRequest_CouponsFetched_AsksForSessionStoreInPagesOf48IncludingClipped()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(1, 1));

        await fake.CreateClient().GetCouponsAsync();

        var body = fake.To(MeijerApiFake.OffersPath).Single().Json;
        Assert.AreEqual(147, body.GetProperty("storeId").GetInt32());
        Assert.AreEqual(48, body.GetProperty("pageSize").GetInt32());
        Assert.AreEqual(1, body.GetProperty("currentPage").GetInt32());
        Assert.AreEqual(0, body.GetProperty("sortType").GetInt32());
        Assert.IsTrue(body.GetProperty("showClippedCoupons").GetBoolean());
    }

    [TestMethod]
    public async Task OfferRepeatedOnLaterPage_CouponsFetched_KeepsFirstCopyOnly()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(3, 1, 2))
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(3, 2, 3));

        var coupons = await fake.CreateClient().GetCouponsAsync();

        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, coupons.Select(c => c.Id).ToList());
    }

    [TestMethod]
    public async Task PagesThatNeverReachCouponCount_CouponsFetched_StopsAfterFiftyPages()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, MeijerApiFake.OffersPage(1000, 1));

        var coupons = await fake.CreateClient().GetCouponsAsync();

        Assert.HasCount(1, coupons);
        Assert.AreEqual(50, fake.To(MeijerApiFake.OffersPath).Count());
    }

    // ---- Errors ----

    [TestMethod]
    public async Task NonZeroResponseCode_CouponsFetched_ThrowsApiExceptionWithResponseMessage()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(MeijerApiFake.OffersPath, """{"responseCode":7,"responseMessage":"Store unavailable","listOfCoupons":[]}""");

        var ex = await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetCouponsAsync());

        StringAssert.Contains(ex.Message, "Store unavailable");
    }

    [TestMethod]
    public async Task ServerError_CouponsFetched_ThrowsApiExceptionNamingStatusAndPath()
    {
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.OffersPath, HttpStatusCode.InternalServerError, "boom");

        var ex = await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetCouponsAsync());

        StringAssert.Contains(ex.Message, "500");
        StringAssert.Contains(ex.Message, "api/offers");
        StringAssert.Contains(ex.Message, "boom");
    }

    [TestMethod]
    public async Task ServerErrorWithLongBody_CouponsFetched_MessageKeepsOnlyFirst300CharactersOfBody()
    {
        var fake = new MeijerApiFake().WithToken()
            .Respond(MeijerApiFake.OffersPath, HttpStatusCode.BadGateway, new string('x', 300) + "TAIL-PAST-300");

        var ex = await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetCouponsAsync());

        StringAssert.Contains(ex.Message, new string('x', 300));
        Assert.IsFalse(ex.Message.Contains("TAIL"), ex.Message);
    }
}
