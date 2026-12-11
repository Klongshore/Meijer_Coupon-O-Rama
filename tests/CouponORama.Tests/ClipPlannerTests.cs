using CouponORama.Core.Models;
using CouponORama.Core.Rules;

namespace CouponORama.Tests;

[TestClass]
public class ClipPlannerTests
{
    private static readonly DateOnly Today = new(2026, 10, 5);
    private static readonly ClipRules DairyRules = new() { Departments = ["Dairy"], BlockKeywords = ["baby"] };

    private static Coupon Make(string id, DiscountType type = DiscountType.AmountOff, decimal value = 1m,
        int daysLeft = 10, string title = "Yogurt", bool clipped = false, bool clippable = true, bool hidden = false) => new()
    {
        Id = id, Title = title, Departments = ["Dairy"], DiscountType = type, Value = value,
        ExpiresOn = Today.AddDays(daysLeft), Clipped = clipped, Clippable = clippable, Hidden = hidden,
    };

    [TestMethod]
    public void MatchedCoupons_Planned_RankedAmountBeforePercentThenValueThenSoonestExpiry()
    {
        var coupons = new[]
        {
            Make("p15", DiscountType.PercentOff, 15m),
            Make("a3-late", value: 3m, daysLeft: 20),
            Make("p30", DiscountType.PercentOff, 30m),
            Make("a5", value: 5m),
            Make("a3-soon", value: 3m, daysLeft: 5),
        };

        var plan = ClipPlanner.Plan(coupons, DairyRules, Today);

        CollectionAssert.AreEqual(
            new[] { "a5", "a3-soon", "a3-late", "p30", "p15" },
            plan.ToClip.Select(p => p.Coupon.Id).ToArray());
    }

    [TestMethod]
    public void EqualValueAndExpiry_Planned_BrokenByOrdinalId()
    {
        var plan = ClipPlanner.Plan([Make("b"), Make("B"), Make("a")], DairyRules, Today);

        CollectionAssert.AreEqual(new[] { "B", "a", "b" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
    }

    [TestMethod]
    public void ClippedExpiredHiddenAndUnclippableCoupons_Planned_ExcludedWithCorrectCounts()
    {
        var coupons = new[]
        {
            Make("ok"),
            Make("already", clipped: true),
            Make("expired", daysLeft: -1),
            Make("hidden", hidden: true),
            Make("locked", clippable: false),
            Make("blocked", title: "Gerber baby yogurt"),
            Make("nomatch") with { Departments = ["Pets"] },
        };

        var plan = ClipPlanner.Plan(coupons, DairyRules, Today);

        CollectionAssert.AreEqual(new[] { "ok" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
        Assert.AreEqual("dept Dairy", plan.ToClip[0].Match.Reason);
        Assert.AreEqual(1, plan.AlreadyClipped);
        Assert.AreEqual(1, plan.Blocked);
        Assert.AreEqual(1, plan.NotMatched);
    }

    [TestMethod]
    public void EmptyRules_Planned_NothingToClip()
    {
        var plan = ClipPlanner.Plan([Make("a"), Make("b")], new ClipRules(), Today);

        Assert.AreEqual(0, plan.ToClip.Count);
        Assert.AreEqual(2, plan.NotMatched);
    }

    [TestMethod]
    public void BudgetWithSomeClipped_Planned_ClipsBestThatFitAndCountsRest()
    {
        var coupons = new List<Coupon> { Make("c1", clipped: true), Make("c2", clipped: true) };
        for (var i = 1; i <= 10; i++) coupons.Add(Make($"m{i}", value: i));

        var plan = ClipPlanner.Plan(coupons, DairyRules, Today, clipBudget: 5);

        CollectionAssert.AreEqual(new[] { "m10", "m9", "m8" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
        Assert.AreEqual(7, plan.OverBudget);
    }

    [TestMethod]
    public void ClippedExpiredCoupon_PlannedWithBudget_DoesNotCountAgainstBudget()
    {
        var coupons = new[] { Make("old", clipped: true, daysLeft: -1), Make("a", value: 2m), Make("b", value: 1m) };

        var plan = ClipPlanner.Plan(coupons, DairyRules, Today, clipBudget: 2);

        Assert.HasCount(2, plan.ToClip);
        Assert.AreEqual(0, plan.OverBudget);
    }

    [TestMethod]
    public void BudgetAlreadyFull_Planned_ClipsNothing()
    {
        var coupons = new[] { Make("c1", clipped: true), Make("c2", clipped: true), Make("c3", clipped: true), Make("a"), Make("b") };

        var plan = ClipPlanner.Plan(coupons, DairyRules, Today, clipBudget: 2);

        Assert.IsEmpty(plan.ToClip);
        Assert.AreEqual(2, plan.OverBudget);
    }

    [TestMethod]
    public void NoBudget_Planned_ClipsAllMatches()
    {
        var plan = ClipPlanner.Plan([Make("a"), Make("b"), Make("c", clipped: true)], DairyRules, Today);

        Assert.HasCount(2, plan.ToClip);
        Assert.AreEqual(0, plan.OverBudget);
    }
}
