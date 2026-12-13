using CouponORama.Core.Models;
using CouponORama.Core.Rules;

namespace CouponORama.Tests;

[TestClass]
public class ClipRuleMatcherTests
{
    private static readonly ClipRules Rules = new()
    {
        Departments = ["Dairy", "Dry Grocery"],
        AllowKeywords = ["tide"],
        BlockKeywords = ["baby"],
    };

    private static Coupon Make(string title, params string[] departments) => new()
    {
        Id = "A", Title = title, Departments = departments,
    };

    [TestMethod]
    public void CouponInChosenDepartment_Evaluated_MatchesWithDepartmentReason()
    {
        var match = new ClipRuleMatcher(Rules).Evaluate(Make("Save $1.00 on Chobani yogurt", "Dairy"));

        Assert.AreEqual(new RuleMatch(MatchKind.Department, "dept Dairy", "Dairy"), match);
        Assert.IsTrue(match.Matched);
    }

    [TestMethod]
    public void AllowKeywordInText_Evaluated_MatchesWithAllowReason()
    {
        var match = new ClipRuleMatcher(Rules).Evaluate(Make("Save $3.00 on Tide PODS", "Paper, Laundry, Cleaning"));

        Assert.AreEqual(new RuleMatch(MatchKind.AllowKeyword, "allow \"tide\""), match);
        Assert.IsTrue(match.Matched);
    }

    [TestMethod]
    public void BlockKeywordInDepartmentCoupon_Evaluated_BlockWinsOverDepartment()
    {
        var match = new ClipRuleMatcher(Rules).Evaluate(Make("Gerber baby yogurt", "Dairy"));

        Assert.AreEqual(new RuleMatch(MatchKind.BlockKeyword, "block \"baby\""), match);
        Assert.IsFalse(match.Matched);
    }

    [TestMethod]
    public void BlockPhraseWithExtraSpacesInText_Evaluated_Blocks()
    {
        var rules = new ClipRules { BlockKeywords = ["cat food"] };

        var match = new ClipRuleMatcher(rules).Evaluate(Make("Wet Cat   Food cans"));

        Assert.AreEqual(MatchKind.BlockKeyword, match.Kind);
    }

    [TestMethod]
    public void CouponInUnchosenDepartmentsWithNoKeywords_Evaluated_NoMatch()
    {
        var match = new ClipRuleMatcher(Rules).Evaluate(Make("Anything", "In Ad", "Pets"));

        Assert.AreEqual(new RuleMatch(MatchKind.None, ""), match);
        Assert.IsFalse(match.Matched);
    }

    [TestMethod]
    public void AllowKeywordInsideLongerWord_Evaluated_NoMatch()
    {
        var match = new ClipRuleMatcher(Rules).Evaluate(Make("Tidewater crackers", "Snacks"));

        Assert.AreEqual(MatchKind.None, match.Kind);
    }

    [TestMethod]
    public void DepartmentCapitalsDiffer_Evaluated_Matches()
    {
        var rules = new ClipRules { Departments = ["dairy"] };

        var match = new ClipRuleMatcher(rules).Evaluate(Make("Milk", "Dairy"));

        Assert.AreEqual(new RuleMatch(MatchKind.Department, "dept Dairy", "Dairy"), match);
    }

    [TestMethod]
    public void AllowKeywordFollowedBySymbol_Evaluated_Matches()
    {
        var rules = new ClipRules { AllowKeywords = ["crest"] };

        var match = new ClipRuleMatcher(rules).Evaluate(Make("Crest® 3DWhite"));

        Assert.AreEqual(MatchKind.AllowKeyword, match.Kind);
    }
}
