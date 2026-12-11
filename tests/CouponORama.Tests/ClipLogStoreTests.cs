using CouponORama.Core.Models;
using CouponORama.Core.Savings;

namespace CouponORama.Tests;

[TestClass]
public class ClipLogStoreTests
{
    private string _path = "";

    [TestInitialize]
    public void CreateTempPath() => _path = Path.Combine(Path.GetTempPath(), $"clip-log-{Guid.NewGuid():N}", "clip-log.csv");

    [TestCleanup]
    public void DeleteTempFolder()
    {
        var dir = Path.GetDirectoryName(_path)!;
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    private static ClipLogEntry Entry(string id, string title = "$1.00 off 1", string description = "Sunbeam Bread") => new(
        new DateTimeOffset(2026, 12, 11, 9, 14, 2, TimeSpan.FromHours(-5)), id, title, description,
        DiscountType.AmountOff, 1m, new DateOnly(2026, 12, 31), "sync");

    [TestMethod]
    public void MissingFile_Load_IsEmpty() => Assert.IsEmpty(ClipLogStore.Load(_path));

    [TestMethod]
    public void MissingFile_Append_CreatesFileWithHeaderFirst()
    {
        Assert.IsTrue(ClipLogStore.Append(_path, Entry("1")));

        Assert.AreEqual(ClipLogStore.Header, File.ReadAllLines(_path)[0]);
    }

    [TestMethod]
    public void TwoEntries_Load_ReturnsBothFieldByField()
    {
        var second = Entry("2") with { DiscountType = DiscountType.PercentOff, Value = 20m, ClippedAt = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.FromHours(1)) };
        ClipLogStore.Append(_path, Entry("1"));
        ClipLogStore.Append(_path, second);

        var log = ClipLogStore.Load(_path);

        CollectionAssert.AreEqual(new[] { Entry("1"), second }, log.ToArray());
        Assert.AreEqual(TimeSpan.FromHours(1), log[1].ClippedAt.Offset);
    }

    [TestMethod]
    public void SameCouponIdTwice_Append_SecondReturnsFalseAndWritesNothing()
    {
        ClipLogStore.Append(_path, Entry("1"));

        Assert.IsFalse(ClipLogStore.Append(_path, Entry("1", title: "changed")));

        Assert.HasCount(2, File.ReadAllLines(_path));
    }

    [TestMethod]
    public void CommasQuotesAndNewlines_RoundTrip_Exactly()
    {
        var entry = Entry("1", title: "Save $1.00, \"any\" Sunbeam", description: "line one\nline two");
        ClipLogStore.Append(_path, entry);

        Assert.AreEqual(entry, ClipLogStore.Load(_path).Single());
    }

    [TestMethod]
    public void KnownEntry_Append_WritesExactLine()
    {
        ClipLogStore.Append(_path, Entry("123"));

        Assert.AreEqual(
            "2026-12-11T09:14:02-05:00,123,$1.00 off 1,Sunbeam Bread,AmountOff,1.00,2026-12-31,sync",
            File.ReadAllLines(_path)[1]);
    }

    [TestMethod]
    public void MalformedRow_Load_ThrowsFormatExceptionNamingFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, ClipLogStore.Header + "\nnot,enough\n");

        var ex = Assert.ThrowsExactly<FormatException>(() => ClipLogStore.Load(_path));

        StringAssert.Contains(ex.Message, $"Could not read the clip log at {_path}");
    }
}
