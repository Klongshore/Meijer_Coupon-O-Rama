namespace CouponORama.Core.Models;

public enum DiscountType
{
    /// <summary>A fixed dollar amount off, e.g. $1.00 off.</summary>
    AmountOff,

    /// <summary>A percentage off, e.g. 20% off.</summary>
    PercentOff,
}

/// <summary>A Meijer digital Coupon available to the mPerks account (see CONTEXT.md).</summary>
public sealed record Coupon
{
    /// <summary>Meijer's offer id (meijerOfferId), as a string.</summary>
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    /// <summary>Meijer Department names, e.g. "Dairy", "In Ad". A Coupon can be in several.</summary>
    public IReadOnlyList<string> Departments { get; init; } = [];
    public DiscountType DiscountType { get; init; }
    public decimal Value { get; init; }
    public bool Manufacturer { get; init; }
    public DateOnly StartsOn { get; init; }
    public DateOnly ExpiresOn { get; init; }
    public bool Clipped { get; init; }
    /// <summary>False when Meijer says this Coupon cannot be clipped.</summary>
    public bool Clippable { get; init; } = true;
    /// <summary>True when the owner hid this Coupon in the Meijer website or app.</summary>
    public bool Hidden { get; init; }

    public bool IsExpired(DateOnly today) => today > ExpiresOn;

    public string DescribeDiscount() => DiscountType switch
    {
        DiscountType.AmountOff => $"${Value:0.00} off",
        DiscountType.PercentOff => $"{Value:0.##}% off",
        _ => Value.ToString("0.00"),
    };
}
