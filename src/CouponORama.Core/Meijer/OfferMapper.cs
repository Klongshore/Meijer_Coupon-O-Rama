using System.Globalization;
using System.Text.RegularExpressions;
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

public static partial class OfferMapper
{
    /// <summary>Maps a Meijer offer to a Coupon, or null when it is not a Coupon (Meijer Bucks, BOGO, unknown type).</summary>
    public static Coupon? ToCoupon(OfferItem item)
    {
        var offer = item.Offer;
        if (offer.IsMeijerBuck) return null;

        DiscountType discountType;
        switch (offer.DiscountTypeId)
        {
            case 1: discountType = DiscountType.AmountOff; break;
            case 2: discountType = DiscountType.PercentOff; break;
            default: return null;
        }

        return new Coupon
        {
            Id = offer.MeijerOfferId.ToString(CultureInfo.InvariantCulture),
            Title = CleanTitle(offer.Title ?? ""),
            Description = (offer.Description ?? "").Trim(),
            Departments = (offer.Departments ?? [])
                .Select(d => d.CategoryName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .ToList(),
            DiscountType = discountType,
            Value = offer.RedeemAmount,
            Manufacturer = offer.ManufacturerCoupon,
            StartsOn = ToDay(offer.RedemptionStartDate),
            ExpiresOn = ToDay(offer.RedemptionEndDate),
            Clipped = item.IsClipped,
            Clippable = item.IsClippable,
            Hidden = item.IsHidden,
        };
    }

    private static string CleanTitle(string title) =>
        Whitespace().Replace(title.Trim(), " ").Replace("$$", "$");

    private static DateOnly ToDay(string value) =>
        DateOnly.FromDateTime(DateTime.Parse(value, CultureInfo.InvariantCulture));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
