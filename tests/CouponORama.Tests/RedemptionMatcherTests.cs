using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Savings;

namespace CouponORama.Tests;

[TestClass]
public class RedemptionMatcherTests
{
    private static ClipLogEntry Clip(string id, string description, decimal value = 1m, DiscountType type = DiscountType.AmountOff,
        string clipped = "2026-12-01", string expires = "2026-12-31") => new(
        new DateTimeOffset(DateTime.Parse(clipped), TimeSpan.Zero), id, $"${value:0.00} off 1", description,
        type, value, DateOnly.Parse(expires), "sync");

    private static Receipt Rcpt(string item, string date = "2026-12-10", params decimal[] savings) =>
        new("R", DateOnly.Parse(date), 999, [new ReceiptItem(null, item)], savings.Length == 0 ? [1m] : savings);

    private static IReadOnlyList<string?> Match(Receipt r, ISet<string> matched, params ClipLogEntry[] log) =>
        RedemptionMatcher.Match(r, log, matched);

    [TestMethod]
    public void OneFittingCoupon_Match_ReturnsItsId() =>
        CollectionAssert.AreEqual(new string?[] { "1" }, Match(Rcpt("SUNBEAM BREAD"), new HashSet<string>(),
            Clip("1", "Sunbeam Giant White Bread")).ToArray());

    [TestMethod]
    public void TwoFittingCoupons_Match_ReturnsNull() =>
        CollectionAssert.AreEqual(new string?[] { null }, Match(Rcpt("SUNBEAM BREAD"), new HashSet<string>(),
            Clip("1", "Sunbeam Giant White Bread"), Clip("2", "Bread Co. Rolls")).ToArray());

    [TestMethod]
    public void ReceiptDateAgainstClipAndExpiry_Match_UsesInclusiveRange()
    {
        var log = Clip("1", "Sunbeam Bread", clipped: "2026-12-05", expires: "2026-12-15");
        Assert.IsNull(Match(Rcpt("SUNBEAM BREAD", "2026-12-04"), new HashSet<string>(), log)[0]);
        Assert.IsNull(Match(Rcpt("SUNBEAM BREAD", "2026-12-16"), new HashSet<string>(), log)[0]);
        Assert.AreEqual("1", Match(Rcpt("SUNBEAM BREAD", "2026-12-05"), new HashSet<string>(), log)[0]);
        Assert.AreEqual("1", Match(Rcpt("SUNBEAM BREAD", "2026-12-15"), new HashSet<string>(), log)[0]);
    }

    [TestMethod]
    public void WrongAmountOrPercentOff_Match_ReturnsNull()
    {
        Assert.IsNull(Match(Rcpt("SUNBEAM BREAD"), new HashSet<string>(), Clip("1", "Sunbeam Bread", value: 0.75m))[0]);
        Assert.IsNull(Match(Rcpt("SUNBEAM BREAD"), new HashSet<string>(), Clip("1", "Sunbeam Bread", type: DiscountType.PercentOff))[0]);
    }

    [TestMethod]
    public void ItemWords_Match_NeedFourLettersAndAWholeWord()
    {
        Assert.IsNull(Match(Rcpt("EGGS"), new HashSet<string>(), Clip("1", "Reiter Dairy Milk 2%"))[0]);
        Assert.AreEqual("1", Match(Rcpt("MILK"), new HashSet<string>(), Clip("1", "Reiter Dairy Milk 2%"))[0]);
        Assert.IsNull(Match(Rcpt("JIF"), new HashSet<string>(), Clip("1", "Jif Peanut Butter"))[0]);
    }

    [TestMethod]
    public void AlreadyMatchedId_Match_IsSkippedAndMatchesAreAdded()
    {
        var log = Clip("1", "Sunbeam Bread");
        Assert.IsNull(Match(Rcpt("SUNBEAM BREAD"), new HashSet<string> { "1" }, log)[0]);

        var matched = new HashSet<string>();
        Match(Rcpt("SUNBEAM BREAD"), matched, log);
        CollectionAssert.AreEquivalent(new[] { "1" }, matched.ToArray());
    }

    [TestMethod]
    public void TwoLinesOneCoupon_Match_SecondIsNull() =>
        CollectionAssert.AreEqual(new string?[] { "1", null },
            Match(Rcpt("SUNBEAM BREAD", "2026-12-10", 1m, 1m), new HashSet<string>(), Clip("1", "Sunbeam Bread")).ToArray());
}
