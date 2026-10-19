using CouponORama.Core.Models;
using CouponORama.Core.Services;

namespace CouponORama.Tests;

[TestClass]
public class CouponWalletTests
{
    private static readonly DateOnly Today = new(2026, 10, 5);

    private static Coupon Make(string id, int daysUntilExpiry = 5) => new()
    {
        Id = id, Title = $"Coupon {id}", Departments = ["Dairy"], DiscountType = DiscountType.AmountOff,
        Value = 1m, ExpiresOn = Today.AddDays(daysUntilExpiry),
    };

    [TestMethod]
    public void UnclippedCoupon_Clipped_IsMarkedClippedAndStored()
    {
        var wallet = new CouponWallet([Make("A")]);

        Assert.IsTrue(wallet.Clip("a").Clipped);
        Assert.IsTrue(wallet.Find("A")!.Clipped);
    }

    [TestMethod]
    public void ClippedCoupon_Unclipped_IsMarkedUnclipped()
    {
        var wallet = new CouponWallet([Make("A") with { Clipped = true }]);

        Assert.IsFalse(wallet.Unclip("A").Clipped);
        Assert.IsFalse(wallet.Find("A")!.Clipped);
    }

    [TestMethod]
    public void UnknownId_Clipped_ThrowsKeyNotFound()
    {
        Assert.ThrowsExactly<KeyNotFoundException>(() => new CouponWallet().Clip("nope"));
    }

    [TestMethod]
    public void UnknownId_Unclipped_ThrowsKeyNotFound()
    {
        Assert.ThrowsExactly<KeyNotFoundException>(() => new CouponWallet().Unclip("nope"));
    }

    [TestMethod]
    public void ExistingId_AddedAgainWithDifferentCase_ThrowsInvalidOperation()
    {
        var wallet = new CouponWallet([Make("A")]);

        Assert.ThrowsExactly<InvalidOperationException>(() => wallet.Add(Make("a")));
    }

    [TestMethod]
    public void ZeroValue_Added_ThrowsArgumentException()
    {
        var wallet = new CouponWallet();

        Assert.ThrowsExactly<ArgumentException>(() => wallet.Add(Make("B") with { Value = 0 }));
    }

    [TestMethod]
    public void PercentOverOneHundred_Added_ThrowsArgumentException()
    {
        var wallet = new CouponWallet();

        Assert.ThrowsExactly<ArgumentException>(() =>
            wallet.Add(Make("C") with { DiscountType = DiscountType.PercentOff, Value = 150 }));
    }

    [TestMethod]
    public void BlankId_Added_ThrowsArgumentException()
    {
        var wallet = new CouponWallet();

        Assert.ThrowsExactly<ArgumentException>(() => wallet.Add(Make(" ")));
    }

    [TestMethod]
    public void MixOfExpiredAndLive_Available_ExcludesExpiredAndSortsByExpiry()
    {
        var wallet = new CouponWallet([Make("LATE", 10), Make("OLD", -1), Make("SOON", 1)]);

        CollectionAssert.AreEqual(new[] { "SOON", "LATE" }, wallet.Available(Today).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public void MixOfExpiredAndLive_Available_LeavesExpiredInAll()
    {
        var wallet = new CouponWallet([Make("LATE", 10), Make("OLD", -1), Make("SOON", 1)]);

        _ = wallet.Available(Today).ToList();

        Assert.HasCount(3, wallet.All);
    }

    [TestMethod]
    public void CouponInDepartment_SearchedByDepartmentName_IsFound()
    {
        var wallet = new CouponWallet([Make("A"), Make("B") with { Departments = ["Produce", "In Ad"] }]);

        Assert.AreEqual("B", wallet.Search("in ad", Today).Single().Id);
        Assert.AreEqual("A", wallet.Search("DAIRY", Today).Single().Id);
    }

    [TestMethod]
    public void CouponWithDescription_SearchedByWordInDescription_IsFound()
    {
        var wallet = new CouponWallet([Make("A") with { Description = "Save on any gallon of milk" }, Make("B")]);

        Assert.AreEqual("A", wallet.Search("MILK", Today).Single().Id);
    }

    [TestMethod]
    public void CouponWithTitle_SearchedByWordInTitle_IsFound()
    {
        var wallet = new CouponWallet([Make("A") with { Title = "Tide Pods" }, Make("B")]);

        Assert.AreEqual("A", wallet.Search("tide", Today).Single().Id);
    }

    [TestMethod]
    public void TermMatchingNothing_Searched_ReturnsEmpty()
    {
        var wallet = new CouponWallet([Make("A")]);

        Assert.IsEmpty(wallet.Search("zzz", Today));
    }

    [TestMethod]
    public void ExpiredCouponMatchingTerm_Searched_IsExcluded()
    {
        var wallet = new CouponWallet([Make("OLD", -1)]);

        Assert.IsEmpty(wallet.Search("dairy", Today));
    }
}
