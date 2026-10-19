using CouponORama.Core.Meijer;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerClientClipTests
{
    private static MeijerApiFake FakeAnswering(string path, string body) =>
        new MeijerApiFake().WithToken().RespondJson(path, body);

    [TestMethod]
    public async Task ClippableCoupon_Clipped_PostsOfferNumberWithClipVendorType()
    {
        var fake = FakeAnswering(MeijerApiFake.ClipPath, """{"code":0,"result":"Success","value":0.0,"rewardType":0}""");

        await fake.CreateClient().ClipAsync("1216906552");

        var clip = fake.To(MeijerApiFake.ClipPath).Single();
        Assert.AreEqual(HttpMethod.Post, clip.Method);
        Assert.AreEqual("api.meijer.com", clip.Uri.Host);
        Assert.AreEqual(1216906552L, clip.Json.GetProperty("meijerOfferId").GetInt64());
        StringAssert.StartsWith(clip.Header("Content-Type"), MeijerApiFake.ClipType);
        StringAssert.Contains(clip.Header("Accept"), MeijerApiFake.ClipType);
        Assert.IsNull(clip.Header("Cookie"));
    }

    [TestMethod]
    public async Task MeijerAcceptsClip_Clipped_ReturnsSuccess()
    {
        var fake = FakeAnswering(MeijerApiFake.ClipPath,
            """{"code":0,"result":"Success","clipTimeStamp":"2026-10-19T16:19:18.8171203Z","value":0.0,"rewardType":0}""");

        var result = await fake.CreateClient().ClipAsync("1216906552");

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, result.Code);
    }

    [TestMethod]
    public async Task MeijerRefusesClip_Clipped_ReturnsFailureWithCodeAndMessage()
    {
        var fake = FakeAnswering(MeijerApiFake.ClipPath, """{"code":5,"result":"Limit reached","value":0.0,"rewardType":0}""");

        var result = await fake.CreateClient().ClipAsync("1216906552");

        Assert.AreEqual(new ClipResult(false, 5, "Limit reached"), result);
    }

    [TestMethod]
    public async Task CodeAndValueSentAsStrings_Clipped_ReadsThemLeniently()
    {
        var fake = FakeAnswering(MeijerApiFake.ClipPath, """{"code":"0","result":"Success","value":"0.0","rewardType":0}""");

        var result = await fake.CreateClient().ClipAsync("1216906552");

        Assert.IsTrue(result.Success);
    }

    [TestMethod]
    public async Task ClippedCoupon_Unclipped_PostsOfferNumberWithUnclipVendorType()
    {
        var fake = FakeAnswering(MeijerApiFake.UnclipPath, """{"code":0,"result":"Success","value":0.0,"rewardType":0}""");

        var result = await fake.CreateClient().UnclipAsync("1216906552");

        Assert.IsTrue(result.Success);
        var unclip = fake.To(MeijerApiFake.UnclipPath).Single();
        Assert.AreEqual(1216906552L, unclip.Json.GetProperty("meijerOfferId").GetInt64());
        StringAssert.StartsWith(unclip.Header("Content-Type"), MeijerApiFake.UnclipType);
    }

    [TestMethod]
    public async Task MeijerRefusesUnclip_Unclipped_ReturnsFailureWithCodeAndMessage()
    {
        var fake = FakeAnswering(MeijerApiFake.UnclipPath, """{"code":"3","result":"Not clipped","value":0.0,"rewardType":0}""");

        var result = await fake.CreateClient().UnclipAsync("1216906552");

        Assert.AreEqual(new ClipResult(false, 3, "Not clipped"), result);
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("")]
    [DataRow("12.5")]
    public async Task NonNumericCouponId_Clipped_ThrowsArgumentExceptionWithoutCallingMeijer(string couponId)
    {
        var fake = new MeijerApiFake().WithToken();

        var ex = await Assert.ThrowsExactlyAsync<ArgumentException>(() => fake.CreateClient().ClipAsync(couponId));

        StringAssert.StartsWith(ex.Message, "Coupon id must be a Meijer offer number.");
        Assert.IsEmpty(fake.To(MeijerApiFake.ClipPath));
    }

    [TestMethod]
    public async Task NonNumericCouponId_Unclipped_ThrowsArgumentException()
    {
        var fake = new MeijerApiFake().WithToken();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => fake.CreateClient().UnclipAsync("abc"));
    }
}
