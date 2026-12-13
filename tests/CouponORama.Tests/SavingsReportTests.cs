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

    private static readonly RedeemedSavings NoRedeemed = new(0m, 0);

    private static SavingsSummary Summary(PotentialSavings month, PotentialSavings all, bool logEmpty = false,
        RedeemedSavings? redeemedMonth = null, RedeemedSavings? redeemedAll = null, bool hasReceipts = false,
        IReadOnlyList<ClipLogEntry>? probable = null) =>
        new(new DateOnly(2026, 12, 11), month, all, logEmpty, redeemedMonth ?? NoRedeemed, redeemedAll ?? NoRedeemed,
            hasReceipts, probable ?? []);

    private static ReceiptRecord Receipt(string id, int month, int day, decimal savings, params string[] probable) =>
        new(id, new DateOnly(2026, month, day), 1, savings, [savings], probable);

    private static ClipLogEntry Logged(string id, string title, string description) => new(
        new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-5)), id, title, description,
        DiscountType.AmountOff, 1m, new DateOnly(2027, 1, 31), "sync");

    private static readonly DateOnly Today = new(2026, 12, 11);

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
        var summary = Summary(
            new PotentialSavings(42.50m, 31, 4), new PotentialSavings(310.25m, 212, 29));
        var expected = string.Join("\n", "Potential savings",
            Expected("This month (December 2026)", "$42.50 from 31 coupons (+4 percent-off)"),
            Expected("All time", "$310.25 from 212 coupons (+29 percent-off)"),
            "", "Redeemed savings (from receipts): none yet.");
        Assert.AreEqual(expected, SavingsReport.Render(summary));
    }

    [TestMethod]
    public void Render_OneCouponNoPercentOff_HasNoParenthesis()
    {
        var one = new PotentialSavings(1m, 1, 0);
        var text = SavingsReport.Render(Summary(one, one));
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

    [TestMethod]
    public void Redeemed_SumsThisMonthsReceipts_AndAllTime()
    {
        using var folder = new TempDataFolder();
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("a", 11, 30, 3.00m));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("b", 12, 1, 4.00m));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("c", 12, 11, 6.00m));

        var summary = SavingsReport.Build(folder.Files, Today);

        Assert.AreEqual(new RedeemedSavings(10.00m, 2), summary.RedeemedThisMonth);
        Assert.AreEqual(new RedeemedSavings(13.00m, 3), summary.RedeemedAllTime);
        Assert.IsTrue(summary.HasReceipts);
    }

    [TestMethod]
    public void UseRate_IsRedeemedOverPotential_AndDashWhenPotentialIsZero()
    {
        var text = SavingsReport.Render(Summary(new PotentialSavings(40m, 10, 0), new PotentialSavings(100m, 30, 0),
            redeemedMonth: new RedeemedSavings(10m, 1), redeemedAll: new RedeemedSavings(27m, 3), hasReceipts: true));
        StringAssert.Contains(text, "Use rate: 25% this month, 27% all time");

        var zero = SavingsReport.Render(Summary(new PotentialSavings(0m, 0, 2), new PotentialSavings(0m, 0, 2),
            redeemedMonth: new RedeemedSavings(10m, 1), redeemedAll: new RedeemedSavings(10m, 1), hasReceipts: true));
        StringAssert.Contains(zero, "Use rate: – this month, – all time");
    }

    [TestMethod]
    public void ProbablyUsed_ThisMonthOnly_NewestFirst_Capped_SkipsMissingIds()
    {
        using var folder = new TempDataFolder();
        for (var i = 0; i < 12; i++)
            ClipLogStore.Append(folder.Files.ClipLog, Logged("c" + i, "$1.00 off 1", "Item " + i));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("old", 11, 30, 1m, "c11"));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("r1", 12, 2, 1m, "c0", "missing", "c1"));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("r2", 12, 9, 1m, "c2", "c3", "c4", "c5", "c6", "c7", "c8", "c9", "c10"));

        var ids = SavingsReport.Build(folder.Files, Today).ProbablyUsedThisMonth.Select(e => e.CouponId).ToList();

        CollectionAssert.AreEqual(new[] { "c2", "c3", "c4", "c5", "c6", "c7", "c8", "c9", "c10", "c0" }, ids);
    }

    [TestMethod]
    public void ProbablyUsed_ListsACouponOnce_EvenIfTwoReceiptsMatchIt()
    {
        using var folder = new TempDataFolder();
        ClipLogStore.Append(folder.Files.ClipLog, Logged("a", "$1.00 off 1", "Bread"));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("r1", 12, 2, 1m, "a"));
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("r2", 12, 9, 1m, "a"));

        Assert.HasCount(1, SavingsReport.Build(folder.Files, Today).ProbablyUsedThisMonth);
    }

    [TestMethod]
    public void NoReceipts_RendersNoneYet_WithoutUseRate()
    {
        var one = new PotentialSavings(1m, 1, 0);
        var text = SavingsReport.Render(Summary(one, one));
        Assert.EndsWith("\n\nRedeemed savings (from receipts): none yet.", text);
        Assert.DoesNotContain("Use rate", text);
    }

    [TestMethod]
    public void EmptyLogAndNoReceipts_RendersOnlyNoCouponsClippedYet()
    {
        using var folder = new TempDataFolder();
        Assert.AreEqual("No coupons clipped yet.", SavingsReport.Render(SavingsReport.Build(folder.Files, Today)));
    }

    [TestMethod]
    public void EmptyLogButReceipts_RendersRedeemedBlockWithDashRate()
    {
        using var folder = new TempDataFolder();
        ReceiptLogStore.Append(folder.Files.Receipts, Receipt("a", 12, 5, 5.00m));

        var text = SavingsReport.Render(SavingsReport.Build(folder.Files, Today));

        var expected = string.Join("\n", "No coupons clipped yet.", "",
            "Redeemed savings (from receipts)",
            Expected("This month (December 2026)", "$5.00 on 1 receipt"),
            Expected("All time", "$5.00 on 1 receipt"),
            "Use rate: – this month, – all time");
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    public void Render_FullExample_MatchesExactText()
    {
        var text = SavingsReport.Render(Summary(
            new PotentialSavings(42.50m, 31, 4), new PotentialSavings(310.25m, 212, 29),
            redeemedMonth: new RedeemedSavings(12.00m, 3), redeemedAll: new RedeemedSavings(85.00m, 21), hasReceipts: true,
            probable: [Logged("1", "$5.00 off 1", "Bounty Paper Towels"), Logged("2", "$1.00 off 1", "Sunbeam Giant White Bread")]));

        var expected = string.Join("\n",
            "Potential savings",
            Expected("This month (December 2026)", "$42.50 from 31 coupons (+4 percent-off)"),
            Expected("All time", "$310.25 from 212 coupons (+29 percent-off)"),
            "",
            "Redeemed savings (from receipts)",
            Expected("This month (December 2026)", "$12.00 on 3 receipts"),
            Expected("All time", "$85.00 on 21 receipts"),
            "Use rate: 28% this month, 27% all time",
            "Probably used this month (from receipts; not confirmed):",
            "  $5.00 off 1  Bounty Paper Towels",
            "  $1.00 off 1  Sunbeam Giant White Bread");
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    public void Truncate_CutsLongText_WithEllipsis()
    {
        Assert.AreEqual("abc", SavingsReport.Truncate("abc", 3));
        Assert.AreEqual("ab…", SavingsReport.Truncate("abcd", 3));
    }
}
