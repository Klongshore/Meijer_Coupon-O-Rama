using CouponORama.Core.Rules;

namespace CouponORama.Tests;

[TestClass]
public class ClipSettingsStoreTests
{
    private string _path = "";

    [TestInitialize]
    public void CreateTempPath() => _path = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}.json");

    [TestCleanup]
    public void DeleteTempFile() => File.Delete(_path);

    [TestMethod]
    public void MissingFile_Loaded_ReturnsDefaults()
    {
        var s = ClipSettingsStore.Load(_path);

        Assert.AreEqual(105, s.ClipBudget);
        Assert.AreEqual(3, s.MinPauseSeconds);
        Assert.AreEqual(27, s.MaxPauseSeconds);
        Assert.AreEqual(17, s.ClipMinutesBeforeBreak);
        Assert.AreEqual(7, s.BreakMinutes);
    }

    [TestMethod]
    public void OnlyBudgetGiven_Loaded_OtherValuesKeepDefaults()
    {
        File.WriteAllText(_path, """{ "clipBudget": 50 }""");

        var s = ClipSettingsStore.Load(_path);

        Assert.AreEqual(50, s.ClipBudget);
        Assert.AreEqual(3, s.MinPauseSeconds);
        Assert.AreEqual(27, s.MaxPauseSeconds);
        Assert.AreEqual(17, s.ClipMinutesBeforeBreak);
        Assert.AreEqual(7, s.BreakMinutes);
    }

    [TestMethod]
    public void CommentsAndTrailingComma_Loaded_Reads()
    {
        File.WriteAllText(_path, """
            {
              // my budget
              "clipBudget": 60,
            }
            """);

        Assert.AreEqual(60, ClipSettingsStore.Load(_path).ClipBudget);
    }

    [TestMethod]
    public void UnreadableJson_Loaded_ThrowsFormatException()
    {
        File.WriteAllText(_path, "{ not json");

        var ex = Assert.ThrowsExactly<FormatException>(() => ClipSettingsStore.Load(_path));

        StringAssert.StartsWith(ex.Message, $"Could not read settings at {_path}: ");
    }

    [TestMethod]
    [DataRow("""{ "clipBudget": 0 }""", "clipBudget must be at least 1.")]
    [DataRow("""{ "minPauseSeconds": -1 }""", "minPauseSeconds must not be negative.")]
    [DataRow("""{ "minPauseSeconds": 10, "maxPauseSeconds": 5 }""", "maxPauseSeconds must not be less than minPauseSeconds.")]
    [DataRow("""{ "clipMinutesBeforeBreak": 0 }""", "clipMinutesBeforeBreak must be more than 0.")]
    [DataRow("""{ "breakMinutes": -1 }""", "breakMinutes must not be negative.")]
    public void InvalidValue_Loaded_ThrowsExactMessage(string json, string expected)
    {
        File.WriteAllText(_path, json);

        var ex = Assert.ThrowsExactly<FormatException>(() => ClipSettingsStore.Load(_path));

        Assert.AreEqual($"Invalid setting in {_path}: {expected}", ex.Message);
    }

    [TestMethod]
    public void MinEqualsMaxPause_Loaded_IsValid()
    {
        File.WriteAllText(_path, """{ "minPauseSeconds": 5, "maxPauseSeconds": 5 }""");

        var s = ClipSettingsStore.Load(_path);

        Assert.AreEqual(5, s.MinPauseSeconds);
        Assert.AreEqual(5, s.MaxPauseSeconds);
    }
}
