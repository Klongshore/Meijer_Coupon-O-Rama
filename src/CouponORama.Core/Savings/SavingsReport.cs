using System.Globalization;
using CouponORama.Core.Models;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Savings;

/// <summary>Dollar total of dollar-off Coupons clipped, plus how many of each type.</summary>
public sealed record PotentialSavings(decimal Dollars, int AmountOffCount, int PercentOffCount);

/// <summary>Exact dollars saved, summed from the mPerks savings on Receipts.</summary>
public sealed record RedeemedSavings(decimal Dollars, int Receipts);

public sealed record SavingsSummary(DateOnly Today, PotentialSavings ThisMonth, PotentialSavings AllTime, bool LogEmpty,
    RedeemedSavings RedeemedThisMonth, RedeemedSavings RedeemedAllTime, bool HasReceipts,
    IReadOnlyList<ClipLogEntry> ProbablyUsedThisMonth);

/// <summary>Potential savings from the Clip log (dollar-off only; percent-off Coupons are counted, not valued) and Redeemed savings from Receipts.</summary>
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

    private const int MaxProbablyUsed = 10;
    private const int ProbablyUsedWidth = 70;

    public static SavingsSummary Build(DataFiles files, DateOnly today)
    {
        var log = ClipLogStore.Load(files.ClipLog);
        var receipts = ReceiptLogStore.Load(files.Receipts);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var thisMonth = receipts.Where(r => r.Date.Year == today.Year && r.Date.Month == today.Month).ToList();

        var byId = new Dictionary<string, ClipLogEntry>();
        foreach (var e in log) byId.TryAdd(e.CouponId, e);
        var probable = thisMonth
            .OrderByDescending(r => r.Date).ThenByDescending(r => r.ReceiptId, StringComparer.Ordinal)
            .SelectMany(r => r.ProbableCouponIds)
            .Distinct(StringComparer.Ordinal)
            .Where(byId.ContainsKey)
            .Select(id => byId[id])
            .Take(MaxProbablyUsed)
            .ToList();

        return new SavingsSummary(
            today,
            Potential(log, monthStart, monthStart.AddMonths(1)),
            Potential(log),
            log.Count == 0,
            Redeemed(thisMonth),
            Redeemed(receipts),
            receipts.Count > 0,
            probable);
    }

    private static RedeemedSavings Redeemed(IReadOnlyCollection<ReceiptRecord> receipts) =>
        new(receipts.Sum(r => r.MperksSavings), receipts.Count);

    public static string Render(SavingsSummary summary)
    {
        if (summary.LogEmpty && !summary.HasReceipts) return "No coupons clipped yet.";
        var month = summary.Today.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("en-US"));
        var lines = new List<string>();
        if (summary.LogEmpty)
            lines.Add("No coupons clipped yet.");
        else
        {
            lines.Add("Potential savings");
            lines.Add(Line($"This month ({month})", summary.ThisMonth));
            lines.Add(Line("All time", summary.AllTime));
        }
        lines.Add("");

        if (!summary.HasReceipts)
        {
            lines.Add("Redeemed savings (from receipts): none yet.");
            return string.Join("\n", lines);
        }

        lines.Add("Redeemed savings (from receipts)");
        lines.Add(RedeemedLine($"This month ({month})", summary.RedeemedThisMonth));
        lines.Add(RedeemedLine("All time", summary.RedeemedAllTime));
        lines.Add($"Use rate: {UseRate(summary.RedeemedThisMonth, summary.ThisMonth)} this month, "
            + $"{UseRate(summary.RedeemedAllTime, summary.AllTime)} all time");
        if (summary.ProbablyUsedThisMonth.Count > 0)
        {
            lines.Add("Probably used this month (from receipts; not confirmed):");
            lines.AddRange(summary.ProbablyUsedThisMonth.Select(e => "  " + Truncate(e.Title + "  " + e.Description, ProbablyUsedWidth)));
        }
        return string.Join("\n", lines);
    }

    /// <summary>Cuts text to at most <paramref name="max"/> characters, ending with an ellipsis when cut.</summary>
    public static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    private static string UseRate(RedeemedSavings redeemed, PotentialSavings potential) =>
        potential.Dollars == 0 ? "–" : (redeemed.Dollars / potential.Dollars).ToString("0%", CultureInfo.InvariantCulture);

    private static string RedeemedLine(string label, RedeemedSavings r) =>
        "  " + label.PadRight(28) + "$" + r.Dollars.ToString("0.00", CultureInfo.InvariantCulture)
        + " on " + r.Receipts + (r.Receipts == 1 ? " receipt" : " receipts");

    private static string Line(string label, PotentialSavings s)
    {
        var text = "  " + label.PadRight(28) + "$" + s.Dollars.ToString("0.00", CultureInfo.InvariantCulture)
            + " from " + s.AmountOffCount + (s.AmountOffCount == 1 ? " coupon" : " coupons");
        return s.PercentOffCount > 0 ? text + " (+" + s.PercentOffCount + " percent-off)" : text;
    }
}
