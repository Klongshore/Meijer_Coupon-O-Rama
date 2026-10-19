using CouponORama.Core.Models;

namespace CouponORama.Core.Meijer;

/// <summary>One entry of <c>listOfCoupons</c> in Meijer's offers response.</summary>
public sealed record OfferItem
{
    public required OfferDetails Offer { get; init; }
    public bool IsClipped { get; init; }
    public bool IsClippable { get; init; }
    public bool IsHidden { get; init; }
}

/// <summary>The <c>offer</c> object inside an <see cref="OfferItem"/>. Only the fields the app uses.</summary>
public sealed record OfferDetails
{
    public long MeijerOfferId { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public IReadOnlyList<OfferDepartment> Departments { get; init; } = [];
    public bool IsMeijerBuck { get; init; }
    public bool ManufacturerCoupon { get; init; }
    public string RedemptionStartDate { get; init; } = "";
    public string RedemptionEndDate { get; init; } = "";
    public decimal RedeemAmount { get; init; }
    public int DiscountTypeId { get; init; }
}

public sealed record OfferDepartment
{
    public string CategoryName { get; init; } = "";
}

public static class OfferMapper
{
    /// <summary>Maps a Meijer offer to a Coupon, or null when it is not a Coupon (Meijer Bucks, BOGO, unknown type).</summary>
    /// <remarks>Signature only: the mapping is still to be implemented for issue #6.</remarks>
    public static Coupon? ToCoupon(OfferItem item) => throw new NotImplementedException();
}
