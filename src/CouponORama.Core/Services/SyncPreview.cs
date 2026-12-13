using CouponORama.Core.Rules;

namespace CouponORama.Core.Services;

/// <summary>Helpers for the Preview table a Sync shows before clipping.</summary>
public static class SyncPreview
{
    /// <summary>Meijer's promotional groupings, which say nothing about the kind of product.</summary>
    private static readonly string[] PromoDepartments = ["In Ad", "Online Deals", "Special Offers"];

    /// <summary>
    /// The Department column for a planned clip: the matched Department, else the Coupon's first
    /// non-promotional Department, else its first Department, else blank.
    /// </summary>
    public static string Department(PlannedClip planned)
    {
        if (planned.Match.Department is { } matched) return matched;

        var departments = planned.Coupon.Departments;
        return departments.FirstOrDefault(d => !PromoDepartments.Contains(d.Trim(), StringComparer.OrdinalIgnoreCase))
            ?? departments.FirstOrDefault()
            ?? "";
    }
}
