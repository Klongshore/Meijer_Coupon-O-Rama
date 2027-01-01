using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Savings;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;
using CouponORama.Core.Sync;
using Microsoft.Extensions.Time.Testing;

namespace CouponORama.Tests.Sync;

[TestClass]
public class SyncWorkflowTests
{
    private readonly FakeMperksAccount _account = new();
    private readonly TempDataFolder _folder = new();
    private readonly List<TimeSpan> _delays = [];
    private readonly SyncWorkflow _workflow;

    public SyncWorkflowTests()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        var env = new SyncEnvironment(time, () => 0.5, (span, _) => { _delays.Add(span); time.Advance(span); return Task.CompletedTask; });
        _workflow = new SyncWorkflow(_account, _folder.Files, env);
    }

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private static Coupon Dairy(string id, decimal value, bool clipped = false, string expires = "2026-12-31") => new()
    {
        Id = id,
        Title = $"${value:0.00} off 1",
        Description = $"Dairy product {id}",
        Departments = ["Dairy"],
        DiscountType = DiscountType.AmountOff,
        Value = value,
        Clipped = clipped,
        ExpiresOn = DateOnly.Parse(expires),
    };

    private void GivenDairyRules() => _folder.WriteRules("""{ "departments": ["Dairy"] }""");

    private IReadOnlyList<Coupon> Cached() => JsonStore.LoadCoupons(_folder.Files.Coupons);

    [TestMethod]
    public async Task NoRulesFile_Prepare_ThrowsBeforeCallingAccount()
    {
        var ex = await Assert.ThrowsExactlyAsync<ClipRulesMissingException>(() => _workflow.PrepareAsync());

        Assert.AreEqual(_folder.Files.Rules, ex.Path);
        Assert.IsEmpty(_account.Calls);
    }

    [TestMethod]
    public async Task OldCache_Prepare_ReplacesCacheWithFetchedCoupons()
    {
        GivenDairyRules();
        JsonStore.SaveCoupons(_folder.Files.Coupons, [Dairy("old", 1)]);
        _account.Coupons.AddRange([Dairy("1", 1), Dairy("2", 2)]);

        await _workflow.PrepareAsync();

        CollectionAssert.AreEquivalent(new[] { "1", "2" }, Cached().Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public async Task ThreeMatchingCoupons_Prepare_PlansAllBestValueFirst()
    {
        GivenDairyRules();
        _account.Coupons.AddRange([Dairy("1", 1), Dairy("2", 3), Dairy("3", 2)]);

        var preparation = await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(new[] { "2", "3", "1" }, preparation.Plan.ToClip.Select(p => p.Coupon.Id).ToArray());
    }

    [TestMethod]
    public async Task CouponExpiredYesterday_Prepare_IsNotPlanned()
    {
        GivenDairyRules();
        _account.Coupons.AddRange([Dairy("1", 1), Dairy("2", 2, expires: "2026-12-10")]);

        var preparation = await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(new[] { "1" }, preparation.Plan.ToClip.Select(p => p.Coupon.Id).ToArray());
    }

    [TestMethod]
    public async Task SecondCouponRefused_Clip_RaisesEventsInOrderAndSavesOnlyClippedOnes()
    {
        var preparation = await PrepareThree();
        _account.ClipResults["2"] = new ClipResult(false, 7, "Not available");
        var events = new List<SyncEvent>();

        await _workflow.ClipAsync(preparation, events.Add);

        events.RemoveAll(e => e is Waiting);
        Assert.HasCount(3, events);
        Assert.AreEqual("1", ((CouponClipped)events[0]).Coupon.Id);
        Assert.AreEqual("2", ((ClipRefused)events[1]).Coupon.Id);
        Assert.AreEqual("3", ((CouponClipped)events[2]).Coupon.Id);
        CollectionAssert.AreEquivalent(new[] { "1", "3" }, Cached().Where(c => c.Clipped).Select(c => c.Id).ToArray());
        Assert.IsFalse(Cached().Single(c => c.Id == "2").Clipped);
    }

    [TestMethod]
    public async Task AuthExpiresMidRun_Clip_PropagatesAndStillSavesEarlierClips()
    {
        var preparation = await PrepareThree();
        _account.ClipErrors["2"] = new MeijerAuthException("expired");

        await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => _workflow.ClipAsync(preparation));

        CollectionAssert.AreEqual(new[] { "1" }, Cached().Where(c => c.Clipped).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public async Task ThreePlanned_Clip_WaitsRandomPauseBetweenClips()
    {
        var preparation = await PrepareThree();

        await _workflow.ClipAsync(preparation);

        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15) }, _delays);
    }

    [TestMethod]
    public async Task ThreePlanned_Clip_RaisesWaitingEventBetweenClips()
    {
        var preparation = await PrepareThree();
        var events = new List<SyncEvent>();

        await _workflow.ClipAsync(preparation, events.Add);

        Assert.HasCount(5, events);
        Assert.IsInstanceOfType<CouponClipped>(events[0]);
        Assert.AreEqual(new Waiting(WaitKind.Pause, TimeSpan.FromSeconds(15)), events[1]);
        Assert.IsInstanceOfType<CouponClipped>(events[2]);
        Assert.AreEqual(new Waiting(WaitKind.Pause, TimeSpan.FromSeconds(15)), events[3]);
        Assert.IsInstanceOfType<CouponClipped>(events[4]);
    }

    [TestMethod]
    public async Task PauseSettings_Clip_UsesThem()
    {
        GivenDairyRules();
        _folder.WriteSettings("""{ "minPauseSeconds": 1, "maxPauseSeconds": 1 }""");
        _account.Coupons.AddRange([Dairy("1", 3), Dairy("2", 2), Dairy("3", 1)]);
        var preparation = await _workflow.PrepareAsync();
        _delays.Clear();

        await _workflow.ClipAsync(preparation);

        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1) }, _delays);
    }

    [TestMethod]
    public async Task BreakSettings_Clip_TakesBreakAfterTheStretch()
    {
        GivenDairyRules();
        _folder.WriteSettings("""{ "clipMinutesBeforeBreak": 1, "breakMinutes": 2, "minPauseSeconds": 30, "maxPauseSeconds": 30 }""");
        _account.Coupons.AddRange([Dairy("1", 5), Dairy("2", 4), Dairy("3", 3), Dairy("4", 2), Dairy("5", 1)]);
        var preparation = await _workflow.PrepareAsync();
        _delays.Clear();

        await _workflow.ClipAsync(preparation);

        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30) },
            _delays);
    }

    [TestMethod]
    public async Task CancelledAfterFirstClip_Clip_StopsAndSavesWhatWasClipped()
    {
        var preparation = await PrepareThree();
        using var cts = new CancellationTokenSource();

        var result = await _workflow.ClipAsync(preparation, e =>
        {
            if (e is CouponClipped) cts.Cancel();
        }, cts.Token);

        Assert.IsTrue(result.Stopped);
        Assert.AreEqual(2, result.NotAttempted);
        CollectionAssert.AreEqual(new[] { "1" }, Cached().Where(c => c.Clipped).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public async Task SecondCouponRefused_Clip_LogsOnlyClippedCouponsWithClockTime()
    {
        var preparation = await PrepareThree();
        _account.ClipResults["2"] = new ClipResult(false, 7, "Not available");

        await _workflow.ClipAsync(preparation);

        var log = ClipLogStore.Load(_folder.Files.ClipLog);
        CollectionAssert.AreEqual(new[] { "1", "3" }, log.Select(e => e.CouponId).ToArray());
        Assert.IsTrue(log.All(e => e.Source == "sync"));
        Assert.AreEqual(new DateTimeOffset(2026, 12, 11, 9, 0, 15, TimeSpan.Zero), log[0].ClippedAt);
    }

    [TestMethod]
    public async Task CouponAlreadyLogged_Clip_StaysOneLine()
    {
        var preparation = await PrepareThree();
        ClipLogStore.Append(_folder.Files.ClipLog, ClipLogStore.EntryFor(Dairy("1", 3), DateTimeOffset.UnixEpoch, "manual"));

        await _workflow.ClipAsync(preparation);

        var log = ClipLogStore.Load(_folder.Files.ClipLog);
        Assert.AreEqual(1, log.Count(e => e.CouponId == "1"));
        Assert.AreEqual("manual", log.Single(e => e.CouponId == "1").Source);
    }

    [TestMethod]
    public async Task AuthExpiresMidRun_Clip_StillLogsEarlierClips()
    {
        var preparation = await PrepareThree();
        _account.ClipErrors["2"] = new MeijerAuthException("expired");

        await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => _workflow.ClipAsync(preparation));

        CollectionAssert.AreEqual(new[] { "1" }, ClipLogStore.Load(_folder.Files.ClipLog).Select(e => e.CouponId).ToArray());
    }

    /// <summary>Three matching Coupons, planned in id order (values 3, 2, 1).</summary>
    private async Task<SyncPreparation> PrepareThree()
    {
        GivenDairyRules();
        _account.Coupons.AddRange([Dairy("1", 3), Dairy("2", 2), Dairy("3", 1)]);
        var preparation = await _workflow.PrepareAsync();
        _delays.Clear();   // the pause between the two fetches isn't a clipping pause
        return preparation;
    }

    [TestMethod]
    public async Task NoSettingsFile_Prepare_UsesDefaultBudget()
    {
        GivenDairyRules();

        var prep = await _workflow.PrepareAsync();

        Assert.AreEqual(105, prep.Settings.ClipBudget);
    }

    [TestMethod]
    public async Task BudgetSetting_Prepare_ClipsOnlyBestThatFit()
    {
        GivenDairyRules();
        _folder.WriteSettings("""{ "clipBudget": 5 }""");
        _account.Coupons.AddRange([Dairy("c1", 1, clipped: true), Dairy("c2", 1, clipped: true), Dairy("old", 1, clipped: true, expires: "2026-12-01")]);
        for (var i = 1; i <= 10; i++) _account.Coupons.Add(Dairy($"m{i}", i));

        var prep = await _workflow.PrepareAsync();

        Assert.AreEqual(2, prep.ClippedOnAccount);
        CollectionAssert.AreEqual(new[] { "m10", "m9", "m8" }, prep.Plan.ToClip.Select(p => p.Coupon.Id).ToArray());
        Assert.AreEqual(7, prep.Plan.OverBudget);
    }

    [TestMethod]
    public async Task InvalidBudget_Prepare_ThrowsFormatExceptionNamingSetting()
    {
        GivenDairyRules();
        _folder.WriteSettings("""{ "clipBudget": 0 }""");

        var ex = await Assert.ThrowsExactlyAsync<FormatException>(() => _workflow.PrepareAsync());

        StringAssert.Contains(ex.Message, "clipBudget");
    }

    // ---- Past purchases (tier 1) ----

    private static Coupon Brand(string id, decimal value, string description) => new()
    {
        Id = id,
        Title = $"${value:0.00} off 1",
        Description = description,
        Departments = ["Bakery"],
        DiscountType = DiscountType.AmountOff,
        Value = value,
        ExpiresOn = new DateOnly(2026, 12, 31),
    };

    private void Bought(params string[] names) =>
        _account.PastPurchases.AddRange(names.Select((n, i) => new PastPurchase(n, $"upc{i}")));

    [TestMethod]
    public async Task BoughtBrandWithNoRules_Prepare_PlansAsTierOneWithReason()
    {
        _folder.WriteRules("{}");
        Bought("Sunbeam Giant White Bread, 22 oz.");
        _account.Coupons.Add(Brand("1", 0.5m, "Sunbeam Giant White Bread"));

        var plan = (await _workflow.PrepareAsync()).Plan;

        var planned = plan.ToClip.Single();
        Assert.AreEqual(1, planned.Match.Tier);
        Assert.AreEqual("bought \"Sunbeam\"", planned.Match.Reason);
    }

    [TestMethod]
    public async Task BoughtBrandAndBlockKeyword_Prepare_BlockedNotPlanned()
    {
        _folder.WriteRules("""{ "blockKeywords": ["bread"] }""");
        Bought("Sunbeam Giant White Bread, 22 oz.");
        _account.Coupons.Add(Brand("1", 0.5m, "Sunbeam Giant White Bread"));

        var plan = (await _workflow.PrepareAsync()).Plan;

        Assert.IsEmpty(plan.ToClip);
        Assert.AreEqual(1, plan.Blocked);
    }

    [TestMethod]
    public async Task BoughtTidePodsAndTidewaterCoupon_Prepare_NotMatched()
    {
        _folder.WriteRules("{}");
        Bought("Tide Pods");
        _account.Coupons.Add(Brand("1", 1m, "Tidewater Crab Cakes"));

        var plan = (await _workflow.PrepareAsync()).Plan;

        Assert.IsEmpty(plan.ToClip);
        Assert.AreEqual(1, plan.NotMatched);
    }

    [TestMethod]
    public async Task BoughtBrandCheapAndDepartmentExpensive_Prepare_BoughtBrandFirst()
    {
        _folder.WriteRules("""{ "departments": ["Dairy"] }""");
        Bought("Sunbeam Giant White Bread");
        _account.Coupons.AddRange([Dairy("dairy", 5), Brand("bread", 0.5m, "Sunbeam Giant White Bread")]);

        var plan = (await _workflow.PrepareAsync()).Plan;

        CollectionAssert.AreEqual(new[] { "bread", "dairy" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 3 }, plan.ToClip.Select(p => p.Match.Tier).ToArray());
    }

    [TestMethod]
    public async Task TwoBoughtBrandCoupons_Prepare_HigherValueFirst()
    {
        _folder.WriteRules("{}");
        Bought("Sunbeam Giant White Bread");
        _account.Coupons.AddRange([Brand("a", 1m, "Sunbeam Bread"), Brand("b", 2m, "Sunbeam Buns")]);

        var plan = (await _workflow.PrepareAsync()).Plan;

        CollectionAssert.AreEqual(new[] { "b", "a" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
    }

    [TestMethod]
    public async Task BoughtStoreBrandProduct_Prepare_IsStoreBrandTierNotBoughtBrand()
    {
        _folder.WriteRules("{}");
        Bought("meijer Heavy Whipping Cream");
        _account.Coupons.Add(Brand("1", 1m, "Meijer Heavy Whipping Cream"));

        var planned = (await _workflow.PrepareAsync()).Plan.ToClip.Single();

        Assert.AreEqual(2, planned.Match.Tier);
        Assert.AreEqual("store brand (heavy)", planned.Match.Reason);
    }

    [TestMethod]
    public async Task BoughtMultiWordStoreBrand_Prepare_FirstWordIsNotABoughtBrand()
    {
        _folder.WriteRules("{}");
        Bought("True Goodness Almond Milk");
        _account.Coupons.Add(Brand("1", 1m, "True Value Hardware"));

        var plan = (await _workflow.PrepareAsync()).Plan;

        Assert.IsEmpty(plan.ToClip);
    }

    [TestMethod]
    public async Task PastPurchasesApiError_Prepare_WarnsAndStillPlansDepartmentMatches()
    {
        GivenDairyRules();
        _account.PastPurchasesError = new MeijerApiException("boom");
        _account.Coupons.Add(Dairy("1", 1));

        var preparation = await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[] { "Couldn't read your past purchases (boom); ranking by Clip rules only." }, preparation.Warnings.ToArray());
        Assert.HasCount(1, preparation.Plan.ToClip);
    }

    [TestMethod]
    public async Task PastPurchasesAuthError_Prepare_Throws()
    {
        GivenDairyRules();
        _account.PastPurchasesError = new MeijerAuthException("expired");

        await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => _workflow.PrepareAsync());
    }

    [TestMethod]
    public async Task DefaultSettings_Prepare_PausesOnceBetweenTheTwoFetches()
    {
        GivenDairyRules();

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(15) }, _delays);
        CollectionAssert.AreEqual(new[] { "ListReceipts 2026-10-27", "GetCoupons", "GetPastPurchases" }, _account.Calls);
    }

    [TestMethod]
    public async Task BudgetRoomForOne_Prepare_PlansTierOneOverTierThree()
    {
        _folder.WriteRules("""{ "departments": ["Dairy"] }""");
        _folder.WriteSettings("""{ "clipBudget": 1 }""");
        Bought("Sunbeam Giant White Bread");
        _account.Coupons.AddRange([Dairy("dairy", 5), Brand("bread", 0.5m, "Sunbeam Giant White Bread")]);

        var plan = (await _workflow.PrepareAsync()).Plan;

        CollectionAssert.AreEqual(new[] { "bread" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
        Assert.AreEqual(1, plan.OverBudget);
    }

    // ---- Store brand tier (tier 2) and brands override ----

    [TestMethod]
    public async Task BrandsOverrideWithNoPastPurchases_Prepare_PlansAsTierOne()
    {
        _folder.WriteRules("""{ "brands": ["chobani"] }""");
        _account.Coupons.Add(Brand("1", 1m, "Chobani Greek Yogurt"));

        var planned = (await _workflow.PrepareAsync()).Plan.ToClip.Single();

        Assert.AreEqual(1, planned.Match.Tier);
        Assert.AreEqual("bought \"chobani\"", planned.Match.Reason);
    }

    [TestMethod]
    public async Task StoreBrandCouponRelatedToPastPurchase_Prepare_PlansAsTierTwo()
    {
        _folder.WriteRules("{}");
        Bought("Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.Add(Brand("1", 1m, "Meijer 2% milk, gallon"));

        var planned = (await _workflow.PrepareAsync()).Plan.ToClip.Single();

        Assert.AreEqual(2, planned.Match.Tier);
        Assert.AreEqual("store brand (milk)", planned.Match.Reason);
    }

    [TestMethod]
    public async Task StoreBrandCouponRelatedToNothing_Prepare_NotMatched()
    {
        _folder.WriteRules("{}");
        Bought("Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.Add(Brand("1", 1m, "Meijer Paper Towels"));

        var plan = (await _workflow.PrepareAsync()).Plan;

        Assert.IsEmpty(plan.ToClip);
        Assert.AreEqual(1, plan.NotMatched);
    }

    [TestMethod]
    public async Task UnrelatedStoreBrandCouponInAllowedDepartment_Prepare_PlansAsTierThree()
    {
        _folder.WriteRules("""{ "departments": ["Bakery"] }""");
        Bought("Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.Add(Brand("1", 1m, "Meijer Paper Towels"));

        var planned = (await _workflow.PrepareAsync()).Plan.ToClip.Single();

        Assert.AreEqual(3, planned.Match.Tier);
    }

    [TestMethod]
    public async Task CouponsInAllThreeTiers_Prepare_PlansTierOneThenTwoThenThree()
    {
        _folder.WriteRules("""{ "departments": ["Dairy"] }""");
        Bought("Sunbeam Giant White Bread", "Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.AddRange([
            Dairy("t3", 5),
            Brand("t2", 1m, "Meijer 2% milk, gallon"),
            Brand("t1", 0.5m, "Sunbeam Giant White Bread")]);

        var plan = (await _workflow.PrepareAsync()).Plan;

        CollectionAssert.AreEqual(new[] { "t1", "t2", "t3" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, plan.ToClip.Select(p => p.Match.Tier).ToArray());
    }

    [TestMethod]
    public async Task StoreBrandsMissing_Prepare_UsesDefaultList()
    {
        _folder.WriteRules("{}");
        Bought("Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.Add(Brand("1", 1m, "True Goodness oat milk"));

        var planned = (await _workflow.PrepareAsync()).Plan.ToClip.Single();

        Assert.AreEqual(2, planned.Match.Tier);
    }

    [TestMethod]
    public async Task StoreBrandsOverridden_Prepare_OnlyTheNewListCounts()
    {
        _folder.WriteRules("""{ "storeBrands": ["Kroger"] }""");
        Bought("Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.AddRange([Brand("meijer", 1m, "Meijer 2% milk"), Brand("kroger", 1m, "Kroger 2% milk")]);

        var plan = (await _workflow.PrepareAsync()).Plan;

        CollectionAssert.AreEqual(new[] { "kroger" }, plan.ToClip.Select(p => p.Coupon.Id).ToArray());
    }

    [TestMethod]
    public async Task StoreBrandCouponAndBlockKeyword_Prepare_BlockedNotPlanned()
    {
        _folder.WriteRules("""{ "blockKeywords": ["gallon"] }""");
        Bought("Reiter Dairy Milk 2% Reduced Fat");
        _account.Coupons.Add(Brand("1", 1m, "Meijer 2% milk, gallon"));

        var plan = (await _workflow.PrepareAsync()).Plan;

        Assert.IsEmpty(plan.ToClip);
        Assert.AreEqual(1, plan.Blocked);
    }

    private static Receipt Rcpt(string id, string date, params decimal[] savings) =>
        new(id, DateOnly.Parse(date), 999, [], savings);

    [TestMethod]
    public async Task Prepare_Always_ListsReceiptsFrom45DaysBack_BeforeFetchingCoupons()
    {
        GivenDairyRules();

        await _workflow.PrepareAsync();

        var list = _account.Calls.IndexOf("ListReceipts 2026-10-27");
        Assert.IsGreaterThanOrEqualTo(0, list);
        Assert.IsLessThan(_account.Calls.IndexOf("GetCoupons"), list);
    }

    [TestMethod]
    public async Task KnownReceipts_Prepare_AreNotFetchedAgain()
    {
        GivenDairyRules();
        ReceiptLogStore.Append(_folder.Files.Receipts, new ReceiptRecord("R-1", new DateOnly(2026, 11, 20), 999, 5m, [5m], []));
        _account.Receipts["R-1"] = Rcpt("R-1", "2026-11-20", 5m);

        var prep = await _workflow.PrepareAsync();

        Assert.DoesNotContain("GetReceipt R-1", _account.Calls);
        Assert.AreEqual(new ReceiptCheck(0, 0m), prep.ReceiptCheck);
    }

    [TestMethod]
    public async Task TwoNewReceipts_Prepare_PauseBetweenAndAppendOldestFirst()
    {
        GivenDairyRules();
        _account.Receipts["R-A"] = Rcpt("R-A", "2026-12-01", 2.50m);
        _account.Receipts["R-B"] = Rcpt("R-B", "2026-11-20", 5m);

        var prep = await _workflow.PrepareAsync();

        var calls = _account.Calls;
        Assert.IsLessThan(calls.IndexOf("GetReceipt R-B"), calls.IndexOf("GetReceipt R-A"));
        Assert.AreEqual(new ReceiptCheck(2, 7.50m), prep.ReceiptCheck);
        CollectionAssert.AreEqual(new[] { "R-B", "R-A" }, ReceiptLogStore.Load(_folder.Files.Receipts).Select(r => r.ReceiptId).ToList());
        // one pause between the two Receipts, one before Past purchases
        Assert.HasCount(2, _delays);
    }

    [TestMethod]
    public async Task ReceiptsError_Prepare_WarnsAndStillPlansCoupons()
    {
        GivenDairyRules();
        _account.Coupons.Add(Dairy("1", 1m));
        _account.ReceiptsError = new MeijerApiException("boom");

        var prep = await _workflow.PrepareAsync();

        CollectionAssert.Contains(prep.Warnings.ToList(), "Couldn't read your receipts (boom); savings may be incomplete.");
        Assert.HasCount(1, prep.Plan.ToClip);
    }

    private static Receipt BreadReceipt(string id, string date) =>
        new(id, DateOnly.Parse(date), 999, [new ReceiptItem(null, "SUNBEAM BREAD")], [1m]);

    private void Clipped(string id) => ClipLogStore.Append(_folder.Files.ClipLog, new ClipLogEntry(
        new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), id, "$1.00 off 1", "Sunbeam Giant White Bread",
        DiscountType.AmountOff, 1m, new DateOnly(2026, 12, 31), "sync"));

    [TestMethod]
    public async Task NewReceiptMatchingClippedCoupon_Prepare_RecordsProbableCouponId()
    {
        GivenDairyRules();
        Clipped("C-1");
        _account.Receipts["R-1"] = BreadReceipt("R-1", "2026-12-10");

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(new[] { "C-1" }, ReceiptLogStore.Load(_folder.Files.Receipts).Single().ProbableCouponIds.ToArray());
    }

    [TestMethod]
    public async Task CouponMatchedOnEarlierRun_Prepare_IsNotMatchedAgain()
    {
        GivenDairyRules();
        Clipped("C-1");
        ReceiptLogStore.Append(_folder.Files.Receipts, new ReceiptRecord("R-0", new DateOnly(2026, 12, 5), 999, 1m, [1m], ["C-1"]));
        _account.Receipts["R-1"] = BreadReceipt("R-1", "2026-12-10");

        await _workflow.PrepareAsync();

        Assert.IsEmpty(ReceiptLogStore.Load(_folder.Files.Receipts).Single(r => r.ReceiptId == "R-1").ProbableCouponIds);
    }

    private static Receipt ItemsReceipt(string id, string date, params ReceiptItem[] items) =>
        new(id, DateOnly.Parse(date), 999, items, []);

    private static PurchaseRecord Purchase(string receiptId, string date, string upc, string receiptName,
        string productName, ProductLookup lookup) => new(receiptId, DateOnly.Parse(date), upc, receiptName, productName, lookup);

    private List<PurchaseRecord> Purchases() => PurchaseLogStore.Load(_folder.Files.Purchases).ToList();

    private bool LookedUp => _account.Calls.Any(c => c.StartsWith("LookUp", StringComparison.Ordinal));

    [TestMethod]
    public async Task ReceiptWithoutItems_Prepare_SavesOnePlaceholderRowAndLooksNothingUp()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10");

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[] { Purchase("R-1", "2026-12-10", "", "", "", ProductLookup.Unknown) }, Purchases());
        Assert.IsFalse(LookedUp);
    }

    [TestMethod]
    public async Task ItemsWithoutUpc_Prepare_SavesOneUnknownRowPerName()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10",
            new(null, "APPLES"), new(null, "PEARS"), new(null, "APPLES"));

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[]
            {
                Purchase("R-1", "2026-12-10", "", "APPLES", "", ProductLookup.Unknown),
                Purchase("R-1", "2026-12-10", "", "PEARS", "", ProductLookup.Unknown),
            },
            Purchases());
        Assert.IsFalse(LookedUp);
    }

    [TestMethod]
    public async Task ReceiptItemsSavedButReceiptNotRecorded_Prepare_DoesNotDuplicateItems()
    {
        GivenDairyRules();
        var saved = Purchase("R-1", "2026-12-10", "", "APPLES", "", ProductLookup.Unknown);
        PurchaseLogStore.Append(_folder.Files.Purchases, [saved]);
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", new ReceiptItem(null, "APPLES"));

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(new[] { saved }, Purchases());
        Assert.AreEqual("R-1", ReceiptLogStore.Load(_folder.Files.Receipts).Single().ReceiptId);
    }

    private static readonly ReceiptItem Bread = new("1110000001", "SUNBEAM BREAD");
    private static readonly ReceiptItem Milk = new("1110000002", "MILK");
    private const string BreadName = "Sunbeam Giant White Bread, 22 oz.";

    [TestMethod]
    public async Task TwoKnownUpcs_Prepare_SavesFullNames()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Bread, Milk);
        _account.Products["1110000001"] = BreadName;
        _account.Products["1110000002"] = "Reiter Dairy Milk 2%";

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[]
            {
                Purchase("R-1", "2026-12-10", "1110000001", "SUNBEAM BREAD", BreadName, ProductLookup.Found),
                Purchase("R-1", "2026-12-10", "1110000002", "MILK", "Reiter Dairy Milk 2%", ProductLookup.Found),
            },
            Purchases());
    }

    [TestMethod]
    public async Task UpcMeijerDoesNotKnow_PreparedTwice_IsUnknownAndLookedUpOnce()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Milk);

        await _workflow.PrepareAsync();
        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[] { Purchase("R-1", "2026-12-10", "1110000002", "MILK", "", ProductLookup.Unknown) }, Purchases());
        Assert.HasCount(1, _account.Calls.Where(c => c == "LookUp 1110000002").ToList());
    }

    [TestMethod]
    public async Task ProductLookupError_Prepare_WarnsLeavesRowsPendingAndStillPlansCoupons()
    {
        GivenDairyRules();
        _account.Coupons.Add(Dairy("1", 1m));
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Bread);
        _account.ProductsError = new MeijerApiException("boom");

        var prep = await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[] { "Couldn't look up product names (boom); will try again next time." }, prep.Warnings.ToList());
        Assert.AreEqual(ProductLookup.Pending, Purchases().Single().Lookup);
        Assert.HasCount(1, prep.Plan.ToClip);
    }

    [TestMethod]
    public async Task ProductLookupErrorCleared_PreparedAgain_FindsNamesWithoutRefetchingTheReceipt()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Bread);
        _account.Products["1110000001"] = BreadName;
        _account.ProductsError = new MeijerApiException("boom");
        await _workflow.PrepareAsync();

        _account.ProductsError = null;
        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[] { Purchase("R-1", "2026-12-10", "1110000001", "SUNBEAM BREAD", BreadName, ProductLookup.Found) }, Purchases());
        Assert.HasCount(1, _account.Calls.Where(c => c == "GetReceipt R-1").ToList());
    }

    [TestMethod]
    public async Task ReceiptsErrorWithPendingUpc_Prepare_StillLooksUpNames()
    {
        GivenDairyRules();
        PurchaseLogStore.Append(_folder.Files.Purchases,
            [Purchase("R-0", "2026-12-01", "1110000001", "SUNBEAM BREAD", "", ProductLookup.Pending)]);
        _account.Products["1110000001"] = BreadName;
        _account.ReceiptsError = new MeijerApiException("boom");

        await _workflow.PrepareAsync();

        Assert.AreEqual(BreadName, Purchases().Single().ProductName);
    }

    [TestMethod]
    public async Task SameUpcTwiceOnReceipt_Prepare_SavesOneRow()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Bread, Bread);

        await _workflow.PrepareAsync();

        Assert.AreEqual("1110000001", Purchases().Single().Upc);
    }

    [TestMethod]
    public async Task UpcFoundOnOlderReceipt_Prepare_CopiesNameWithoutLookup()
    {
        GivenDairyRules();
        var older = Purchase("R-0", "2026-12-01", "1110000001", "SUNBEAM BREAD", BreadName, ProductLookup.Found);
        PurchaseLogStore.Append(_folder.Files.Purchases, [older]);
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Bread);

        await _workflow.PrepareAsync();

        CollectionAssert.AreEqual(
            new[] { older, Purchase("R-1", "2026-12-10", "1110000001", "SUNBEAM BREAD", BreadName, ProductLookup.Found) },
            Purchases());
        Assert.IsFalse(LookedUp);
    }

    [TestMethod]
    public async Task SecondBatchFails_Prepare_KeepsNamesFromTheFirstBatch()
    {
        GivenDairyRules();
        var upcs = Enumerable.Range(1, 25).Select(i => $"11100000{i:00}").ToList();
        PurchaseLogStore.Append(_folder.Files.Purchases,
            upcs.Select(u => Purchase("R-0", "2026-12-01", u, "ITEM", "", ProductLookup.Pending)).ToList());
        foreach (var upc in upcs) _account.Products[upc] = $"Brand Product {upc}";
        // The pause before each batch is the moment to break the lookup after the first one.
        var env = new SyncEnvironment(TimeProvider.System, () => 0.5, (_, _) =>
        {
            if (LookedUp) _account.ProductsError = new HttpRequestException("offline");
            return Task.CompletedTask;
        });

        await new SyncWorkflow(_account, _folder.Files, env).PrepareAsync();

        var states = Purchases().Select(p => p.Lookup).ToList();
        CollectionAssert.AreEqual(Enumerable.Repeat(ProductLookup.Found, 20).ToList(), states.Take(20).ToList());
        CollectionAssert.AreEqual(Enumerable.Repeat(ProductLookup.Pending, 5).ToList(), states.Skip(20).ToList());
    }

    [TestMethod]
    public async Task ProductLookupAuthError_Prepare_Throws()
    {
        GivenDairyRules();
        _account.Receipts["R-1"] = ItemsReceipt("R-1", "2026-12-10", Bread);
        _account.ProductsError = new MeijerAuthException("expired");

        await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => _workflow.PrepareAsync());
    }
}
