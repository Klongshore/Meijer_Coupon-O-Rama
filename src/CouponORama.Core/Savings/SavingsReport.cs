using System.Globalization;
using CouponORama.Core.Models;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Savings;

/// <summary>Dollar total of dollar-off Coupons clipped, plus how many of each type.</summary>
public sealed record PotentialSavings(decimal Dollars, int AmountOffCount, int PercentOffCount);

public sealed record SavingsSummary(DateOnly Today, PotentialSavings ThisMonth, PotentialSavings AllTime, bool LogEmpty);

/// <summary>Potential savings from the Clip log: dollar-off only; percent-off Coupons are counted, not valued.</summary>
public static class SavingsReport
{
    public static PotentialSavings Potential(IEnumerable<ClipLogEntry> log, DateOnly? from = null, DateOnly? toExclusive = null)
    {
        var inRange = log.Where(e =>
        {
            var day = DateOnly.FromDateTime(e.ClippedAt.DateTime);
            return (from is null || day >= from) && (toExclusive is null || day < toExclusive);
        }).ToList();
        var amountOff = inRange.Where(e => e.DiscountType == DiscountType.AmountOff).ToList();
        return new PotentialSavings(
            amountOff.Sum(e => e.Value),
            amountOff.Count,
            inRange.Count(e => e.DiscountType == DiscountType.PercentOff));
    }

    public static SavingsSummary Build(DataFiles files, DateOnly today)
    {
        var log = ClipLogStore.Load(files.ClipLog);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        return new SavingsSummary(
            today,
            Potential(log, monthStart, monthStart.AddMonths(1)),
            Potential(log),
            log.Count == 0);
    }

    public static string Render(SavingsSummary summary)
    {
        if (summary.LogEmpty) return "No coupons clipped yet.";
        var month = summary.Today.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("en-US"));
        return string.Join("\n",
            "Potential savings",
            Line($"This month ({month})", summary.ThisMonth),
            Line("All time", summary.AllTime));
    }

    private static string Line(string label, PotentialSavings s)
    {
        var text = "  " + label.PadRight(28) + "$" + s.Dollars.ToString("0.00", CultureInfo.InvariantCulture)
            + " from " + s.AmountOffCount + (s.AmountOffCount == 1 ? " coupon" : " coupons");
        return s.PercentOffCount > 0 ? text + " (+" + s.PercentOffCount + " percent-off)" : text;
    }
}
