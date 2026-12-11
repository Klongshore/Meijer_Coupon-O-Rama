using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Savings;
using CouponORama.Core.Storage;
using CouponORama.Core.Sync;
using Microsoft.Extensions.Time.Testing;

namespace CouponORama.Tests.Sync;

[TestClass]
public class ManualClipTests
{
    private readonly FakeMperksAccount _account = new();
    private readonly TempDataFolder _folder = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));

    public ManualClipTests() => _time.SetLocalTimeZone(TimeZoneInfo.Utc);

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private static Coupon Dairy(string id, bool clipped = false) => new()
    {
        Id = id, Title = "$3.00 off 1", Description = $"Dairy product {id}", Departments = ["Dairy"],
        DiscountType = DiscountType.AmountOff, Value = 3m, Clipped = clipped, ExpiresOn = new DateOnly(2026, 12, 31),
    };

    private void Cache(params Coupon[] coupons) => JsonStore.SaveCoupons(_folder.Files.Coupons, coupons);

    private Task<ManualClipResult> Run(string id, bool clip) =>
        ManualClip.RunAsync(_account, _folder.Files, _time, id, clip);

    [TestMethod]
    public async Task CachedCoupon_Clip_IsLoggedAsManualAndCachedAsClipped()
    {
        Cache(Dairy("1"));

        var r = await Run("1", clip: true);

        Assert.IsTrue(r.Cached);
        Assert.IsTrue(r.Logged);
        Assert.AreEqual("$3.00 off 1", r.Title);
        var entry = ClipLogStore.Load(_folder.Files.ClipLog).Single();
        Assert.AreEqual("manual", entry.Source);
        Assert.AreEqual(_time.GetLocalNow(), entry.ClippedAt);
        Assert.IsTrue(JsonStore.LoadCoupons(_folder.Files.Coupons).Single().Clipped);
    }

    [TestMethod]
    public async Task UncachedCoupon_Clip_IsNotLoggedAndCreatesNoLogFile()
    {
        var r = await Run("9", clip: true);

        Assert.AreEqual("9", r.Title);
        Assert.IsFalse(r.Cached);
        Assert.IsFalse(r.Logged);
        Assert.IsFalse(File.Exists(_folder.Files.ClipLog));
    }

    [TestMethod]
    public async Task RefusedClip_ChangesNeitherCacheNorLog()
    {
        Cache(Dairy("1"));
        await Run("1", clip: true);
        Cache(Dairy("2"));
        var cacheBefore = File.ReadAllText(_folder.Files.Coupons);
        var logBefore = File.ReadAllText(_folder.Files.ClipLog);
        _account.ClipResults["2"] = new ClipResult(false, 7, "No");

        var r = await Run("2", clip: true);

        Assert.IsFalse(r.Result.Success);
        Assert.AreEqual(cacheBefore, File.ReadAllText(_folder.Files.Coupons));
        Assert.AreEqual(logBefore, File.ReadAllText(_folder.Files.ClipLog));
    }

    [TestMethod]
    public async Task Unclip_LeavesLogUnchangedAndUnclipsCache()
    {
        Cache(Dairy("1"));
        await Run("1", clip: true);
        var logBefore = File.ReadAllText(_folder.Files.ClipLog);

        var r = await Run("1", clip: false);

        Assert.IsTrue(r.Cached);
        Assert.IsFalse(r.Logged);
        Assert.AreEqual(logBefore, File.ReadAllText(_folder.Files.ClipLog));
        Assert.IsFalse(JsonStore.LoadCoupons(_folder.Files.Coupons).Single().Clipped);
    }

    [TestMethod]
    public async Task AlreadyLoggedCoupon_Clip_IsNotLoggedAgain()
    {
        Cache(Dairy("1"));
        await Run("1", clip: true);
        await Run("1", clip: false);

        var r = await Run("1", clip: true);

        Assert.IsFalse(r.Logged);
        Assert.HasCount(1, ClipLogStore.Load(_folder.Files.ClipLog));
    }
}
