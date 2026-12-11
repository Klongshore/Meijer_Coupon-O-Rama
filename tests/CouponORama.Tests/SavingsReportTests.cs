using CouponORama.Core.Models;
using CouponORama.Core.Savings;
using CouponORama.Tests.Sync;

namespace CouponORama.Tests;

[TestClass]
public class SavingsReportTests
{
    private static ClipLogEntry Entry(DiscountType type, decimal value, int month = 12, int day = 11) => new(
        new DateTimeOffset(2026, month, day, 9, 0, 0, TimeSpan.FromHours(-5)), Guid.NewGuid().ToString("N"),
        "t", "d", type, value, new DateOnly(2027, 1, 31), "sync");

    private static string Expected(string label, string rest) => "  " + label.PadRight(28) + rest;

    [TestMethod]
    public void Potential_SumsDollarOffOnly_AndCountsEachType()
    {
        var result = SavingsReport.Potential(
            [Entry(DiscountType.AmountOff, 1.00m), Entry(DiscountType.AmountOff, 2.50m), Entry(DiscountType.PercentOff, 20m)]);
        Assert.AreEqual(new PotentialSavings(3.50m, 2, 1), result);
    }

    [TestMethod]
    public void Month_Bounds_AreInclusiveStartExclusiveEnd()
    {
        using var folder = new TempDataFolder();
        foreach (var (m, d) in new[] { (11, 30), (12, 1), (12, 31) })
            ClipLogStore.Append(folder.Files.ClipLog, Entry(DiscountType.AmountOff, 1m, m, d));

        var summary = SavingsReport.Build(folder.Files, new DateOnly(2026, 12, 11));

        Assert.AreEqual(2, summary.ThisMonth.AmountOffCount);
        Assert.AreEqual(3, summary.AllTime.AmountOffCount);
    }

    [TestMethod]
    public void Render_MatchesExample()
    {
        var summary = new SavingsSummary(new DateOnly(2026, 12, 11),
            new PotentialSavings(42.50m, 31, 4), new PotentialSavings(310.25m, 212, 29), false);
        var expected = string.Join("\n", "Potential savings",
            Expected("This month (December 2026)", "$42.50 from 31 coupons (+4 percent-off)"),
            Expected("All time", "$310.25 from 212 coupons (+29 percent-off)"));
        Assert.AreEqual(expected, SavingsReport.Render(summary));
    }

    [TestMethod]
    public void Render_OneCouponNoPercentOff_HasNoParenthesis()
    {
        var one = new PotentialSavings(1m, 1, 0);
        var text = SavingsReport.Render(new SavingsSummary(new DateOnly(2026, 12, 11), one, one, false));
        StringAssert.Contains(text, "$1.00 from 1 coupon\n");
        Assert.DoesNotContain("(", text.Split('\n')[2]);
        Assert.DoesNotContain("percent-off", text);
    }

    [TestMethod]
    public void EmptyLog_Renders_NoCouponsClippedYet()
    {
        using var folder = new TempDataFolder();
        var summary = SavingsReport.Build(folder.Files, new DateOnly(2026, 12, 11));
        Assert.IsTrue(summary.LogEmpty);
        Assert.AreEqual("No coupons clipped yet.", SavingsReport.Render(summary));
    }

    [TestMethod]
    public void Build_ReadsHandWrittenClipLog()
    {
        using var folder = new TempDataFolder();
        File.WriteAllText(folder.Files.ClipLog, string.Join("\n",
            ClipLogStore.Header,
            "2026-12-02T09:00:00-05:00,a,$1.00 off 1,Bread,AmountOff,1.00,2026-12-31,sync",
            "2026-12-03T09:00:00-05:00,b,20% off,Milk,PercentOff,20.00,2026-12-31,sync",
            "2026-11-03T09:00:00-05:00,c,$2.50 off 1,Eggs,AmountOff,2.50,2026-12-31,manual") + "\n");

        var summary = SavingsReport.Build(folder.Files, new DateOnly(2026, 12, 11));

        Assert.AreEqual(new PotentialSavings(1.00m, 1, 1), summary.ThisMonth);
        Assert.AreEqual(new PotentialSavings(3.50m, 2, 1), summary.AllTime);
    }
}
