using CouponORama.Core.Models;
using CouponORama.Core.Rules;
using CouponORama.Core.Services;

namespace CouponORama.Tests.Sync;

[TestClass]
public class SyncPreviewTests
{
    private static PlannedClip Planned(RuleMatch match, params string[] departments) =>
        new(new Coupon { Id = "1", Title = "Tide", Departments = departments }, match);

    private static readonly RuleMatch AllowTide = new(MatchKind.AllowKeyword, "allow \"tide\"");

    [TestMethod]
    public void MatchedByDepartment_Department_IsTheMatchedDepartment()
    {
        var planned = Planned(new RuleMatch(MatchKind.Department, "reworded reason", "Paper, Laundry, Cleaning"),
            "In Ad", "Dairy", "Paper, Laundry, Cleaning");

        Assert.AreEqual("Paper, Laundry, Cleaning", SyncPreview.Department(planned));
    }

    [TestMethod]
    public void MatchedByKeywordInPromoDepartments_Department_SkipsInAdOnlineDealsAndSpecialOffers()
    {
        var planned = Planned(AllowTide, "In Ad", "Online Deals", "Special Offers", "Paper, Laundry, Cleaning");

        Assert.AreEqual("Paper, Laundry, Cleaning", SyncPreview.Department(planned));
    }

    [TestMethod]
    public void OnlyPromoDepartments_Department_FallsBackToFirstDepartment()
    {
        Assert.AreEqual("Special Offers", SyncPreview.Department(Planned(AllowTide, "Special Offers", "In Ad")));
    }

    [TestMethod]
    public void NoDepartments_Department_IsBlank()
    {
        Assert.AreEqual("", SyncPreview.Department(Planned(AllowTide)));
    }
}
