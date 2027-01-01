using CouponORama.Core.Savings;
using CouponORama.Tests.Sync;

namespace CouponORama.Tests;

[TestClass]
public class PurchaseLogStoreTests
{
    private static readonly PurchaseRecord Bread = new("R-1001", new DateOnly(2026, 11, 20), "1110000001",
        "SUNBEAM BREAD", "Sunbeam Giant White Bread, 22 oz.", ProductLookup.Found);
    private static readonly PurchaseRecord Milk = new("R-1001", new DateOnly(2026, 11, 20), "1110000002",
        "MILK", "", ProductLookup.Pending);
    private static readonly PurchaseRecord Produce = new("R-1002", new DateOnly(2026, 11, 21), "",
        "APPLES", "", ProductLookup.Unknown);

    [TestMethod]
    public void AppendThenLoad_RoundTripsWithExactHeaderAndLine()
    {
        using var folder = new TempDataFolder();
        var path = folder.Files.Purchases;

        PurchaseLogStore.Append(path, [Bread, Milk]);
        PurchaseLogStore.Append(path, [Produce]);

        CollectionAssert.AreEqual(
            new[]
            {
                "receiptId,date,upc,receiptName,productName,lookup",
                "R-1001,2026-11-20,1110000001,SUNBEAM BREAD,\"Sunbeam Giant White Bread, 22 oz.\",found",
                "R-1001,2026-11-20,1110000002,MILK,,pending",
                "R-1002,2026-11-21,,APPLES,,unknown",
            },
            File.ReadAllLines(path));
        CollectionAssert.AreEqual(new[] { Bread, Milk, Produce }, PurchaseLogStore.Load(path).ToList());
    }

    [TestMethod]
    public void MissingFile_Loaded_IsEmpty()
    {
        using var folder = new TempDataFolder();

        Assert.IsEmpty(PurchaseLogStore.Load(folder.Files.Purchases));
    }

    [TestMethod]
    [DataRow("R-1,11/20/2026,1110000001,MILK,,pending", "line 2 has an invalid date '11/20/2026'")]
    [DataRow("R-1,2026-11-20,1110000001,MILK,,maybe", "line 2 has an invalid lookup 'maybe'")]
    [DataRow("R-1,2026-11-20,1110000001,MILK,,1", "line 2 has an invalid lookup '1'")]
    [DataRow("R-1,2026-11-20,1110000001", "line 2 has 3 fields, expected 6")]
    public void BadRow_Loaded_ThrowsFormatExceptionNamingTheProblem(string row, string problem)
    {
        using var folder = new TempDataFolder();
        File.WriteAllText(folder.Files.Purchases, PurchaseLogStore.Header + "\n" + row + "\n");

        var ex = Assert.ThrowsExactly<FormatException>(() => PurchaseLogStore.Load(folder.Files.Purchases));

        Assert.Contains(problem, ex.Message);
    }

    [TestMethod]
    public void ExistingRows_ReplaceAll_KeepsOnlyTheNewRowsAndNoTempFile()
    {
        using var folder = new TempDataFolder();
        var path = folder.Files.Purchases;
        PurchaseLogStore.Append(path, [Bread, Milk]);

        PurchaseLogStore.ReplaceAll(path, [Produce]);

        CollectionAssert.AreEqual(new[] { Produce }, PurchaseLogStore.Load(path).ToList());
        Assert.IsFalse(File.Exists(path + ".tmp"));
    }
}
