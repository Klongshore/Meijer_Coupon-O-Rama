using CouponORama.Core.Models;

namespace CouponORama.Tests;

[TestClass]
public class CouponTests
{
    private static readonly DateOnly Today = new(2026, 10, 5);

    private static Coupon Make(DiscountType type, decimal value, DateOnly? expiresOn = null) => new()
    {
        Id = "A", Title = "T", DiscountType = type, Value = value, ExpiresOn = expiresOn ?? Today,
    };

    [TestMethod]
    public void AmountOff_Described_ShowsDollarsWithTwoDecimals()
    {
        Assert.AreEqual("$1.00 off", Make(DiscountType.AmountOff, 1m).DescribeDiscount());
        Assert.AreEqual("$2.50 off", Make(DiscountType.AmountOff, 2.5m).DescribeDiscount());
    }

    [TestMethod]
    public void PercentOff_Described_ShowsPercentWithoutTrailingZeros()
    {
        Assert.AreEqual("20% off", Make(DiscountType.PercentOff, 20m).DescribeDiscount());
        Assert.AreEqual("12.5% off", Make(DiscountType.PercentOff, 12.5m).DescribeDiscount());
    }

    [TestMethod]
    public void ExpiryDateBeforeToday_CheckedForExpiry_IsExpired()
    {
        Assert.IsTrue(Make(DiscountType.AmountOff, 1m, Today.AddDays(-1)).IsExpired(Today));
    }

    [TestMethod]
    public void ExpiryDateIsToday_CheckedForExpiry_IsNotExpired()
    {
        Assert.IsFalse(Make(DiscountType.AmountOff, 1m, Today).IsExpired(Today));
    }

    [TestMethod]
    public void NewCoupon_Created_DefaultsToClippableUnclippedAndVisible()
    {
        var coupon = Make(DiscountType.AmountOff, 1m);

        Assert.IsTrue(coupon.Clippable);
        Assert.IsFalse(coupon.Clipped);
        Assert.IsFalse(coupon.Hidden);
        Assert.IsEmpty(coupon.Departments);
    }
}
