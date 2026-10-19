using CouponORama.Core.Meijer;
using CouponORama.Core.Models;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class OfferMapperTests
{
    private static OfferItem Item(OfferDetails offer, bool clipped = false, bool clippable = true, bool hidden = false) =>
        new() { Offer = offer, IsClipped = clipped, IsClippable = clippable, IsHidden = hidden };

    private static OfferDetails DollarOff() => new()
    {
        MeijerOfferId = 1216906552,
        Title = "$$3.00 off 1                                                 ",
        Description = "  Tide Liquid Laundry Detergent  ",
        Departments = [new() { CategoryName = "In Ad" }, new() { CategoryName = "Paper, Laundry, Cleaning" }],
        ManufacturerCoupon = true,
        RedemptionStartDate = "2026-10-14T00:00:00",
        RedemptionEndDate = "2026-10-27T23:59:59",
        RedeemAmount = 3m,
        DiscountTypeId = 1,
    };

    [TestMethod]
    public void MeijerBuckOffer_Mapped_IsExcluded()
    {
        Assert.IsNull(OfferMapper.ToCoupon(Item(DollarOff() with { IsMeijerBuck = true })));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(4)]
    public void OfferWithNonCouponDiscountType_Mapped_IsExcluded(int discountTypeId)
    {
        Assert.IsNull(OfferMapper.ToCoupon(Item(DollarOff() with { DiscountTypeId = discountTypeId })));
    }

    [TestMethod]
    public void DollarOffOffer_Mapped_BecomesAmountOffCouponWithItsValue()
    {
        var coupon = OfferMapper.ToCoupon(Item(DollarOff()))!;

        Assert.AreEqual(DiscountType.AmountOff, coupon.DiscountType);
        Assert.AreEqual(3m, coupon.Value);
    }

    [TestMethod]
    public void PercentOffOffer_Mapped_BecomesPercentOffCouponWithThePercent()
    {
        var coupon = OfferMapper.ToCoupon(Item(DollarOff() with { DiscountTypeId = 2, RedeemAmount = 30m }))!;

        Assert.AreEqual(DiscountType.PercentOff, coupon.DiscountType);
        Assert.AreEqual(30m, coupon.Value);
    }

    [TestMethod]
    public void OfferId_Mapped_BecomesCouponIdString()
    {
        Assert.AreEqual("1216906552", OfferMapper.ToCoupon(Item(DollarOff()))!.Id);
    }

    [TestMethod]
    [DataRow("$$3.00 off 1                                                 ", "$3.00 off 1")]
    [DataRow("  $$2.50   off \t 2  ", "$2.50 off 2")]
    [DataRow("30% off 1   ", "30% off 1")]
    public void PaddedTitleWithDoubledDollarSign_Mapped_IsTrimmedCollapsedAndSingleDollar(string raw, string expected)
    {
        Assert.AreEqual(expected, OfferMapper.ToCoupon(Item(DollarOff() with { Title = raw }))!.Title);
    }

    [TestMethod]
    public void PaddedDescription_Mapped_IsTrimmed()
    {
        Assert.AreEqual("Tide Liquid Laundry Detergent", OfferMapper.ToCoupon(Item(DollarOff()))!.Description);
    }

    [TestMethod]
    public void OfferInSameCategoryUnderSeveralSubcategories_Mapped_ListsEachDepartmentOnceInOriginalOrder()
    {
        var offer = DollarOff() with
        {
            Departments =
            [
                new() { CategoryName = "Special Offers" },
                new() { CategoryName = "Produce" },
                new() { CategoryName = "Produce" },
                new() { CategoryName = "Produce" },
            ],
        };

        var coupon = OfferMapper.ToCoupon(Item(offer))!;

        CollectionAssert.AreEqual(new[] { "Special Offers", "Produce" }, coupon.Departments.ToList());
    }

    [TestMethod]
    public void RedemptionDates_Mapped_BecomeStartAndExpiryDays()
    {
        var coupon = OfferMapper.ToCoupon(Item(DollarOff()))!;

        Assert.AreEqual(new DateOnly(2026, 10, 14), coupon.StartsOn);
        Assert.AreEqual(new DateOnly(2026, 10, 27), coupon.ExpiresOn);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ManufacturerFlag_Mapped_IsCarriedOver(bool manufacturer)
    {
        var coupon = OfferMapper.ToCoupon(Item(DollarOff() with { ManufacturerCoupon = manufacturer }))!;

        Assert.AreEqual(manufacturer, coupon.Manufacturer);
    }

    [TestMethod]
    public void ClippedHiddenUnclippableOffer_Mapped_CarriesAllThreeFlags()
    {
        var coupon = OfferMapper.ToCoupon(Item(DollarOff(), clipped: true, clippable: false, hidden: true))!;

        Assert.IsTrue(coupon.Clipped);
        Assert.IsFalse(coupon.Clippable);
        Assert.IsTrue(coupon.Hidden);
    }
}
