using CouponORama.Core.Savings;
using CouponORama.Tests.Sync;

namespace CouponORama.Tests;

[TestClass]
public class ReceiptLogStoreTests
{
    [TestMethod]
    public void AppendThenLoad_RoundTripsWithExactHeaderAndLine()
    {
        using var folder = new TempDataFolder();
        var path = folder.Files.Receipts;
        var record = new ReceiptRecord("R-1001", new DateOnly(2026, 11, 20), 999, 5.00m, [5.00m], []);

        Assert.IsEmpty(ReceiptLogStore.Load(path));
        ReceiptLogStore.Append(path, record);
        ReceiptLogStore.Append(path, new ReceiptRecord("R-1002", new DateOnly(2026, 11, 21), 999, 6.50m, [5.00m, 1.50m], ["12", "34"]));

        CollectionAssert.AreEqual(
            new[] { "receiptId,date,store,mperksSavings,lines,probableCouponIds", "R-1001,2026-11-20,999,5.00,5.00,", "R-1002,2026-11-21,999,6.50,5.00;1.50,12;34" },
            File.ReadAllLines(path));
        var loaded = ReceiptLogStore.Load(path);
        Assert.HasCount(2, loaded);
        Assert.AreEqual("R-1001", loaded[0].ReceiptId);
        Assert.AreEqual(new DateOnly(2026, 11, 20), loaded[0].Date);
        Assert.AreEqual(5.00m, loaded[0].MperksSavings);
        Assert.IsEmpty(loaded[0].ProbableCouponIds);
        CollectionAssert.AreEqual(new[] { 5.00m, 1.50m }, loaded[1].Lines.ToList());
        CollectionAssert.AreEqual(new[] { "12", "34" }, loaded[1].ProbableCouponIds.ToList());
    }
}
