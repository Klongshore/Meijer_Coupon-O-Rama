using CouponORama.Core.Rules;

namespace CouponORama.Tests;

[TestClass]
public class ClipRulesStoreTests
{
    private string _path = "";

    [TestInitialize]
    public void CreateTempPath() => _path = Path.Combine(Path.GetTempPath(), $"rules-{Guid.NewGuid():N}.json");

    [TestCleanup]
    public void DeleteTempFile() => File.Delete(_path);

    [TestMethod]
    public void MissingFile_Loaded_ReturnsNull()
    {
        Assert.IsNull(ClipRulesStore.Load(_path));
    }

    [TestMethod]
    public void FileWithCommentsAndTrailingComma_Loaded_ReadsRules()
    {
        File.WriteAllText(_path, """
            {
              // chosen departments
              "departments": ["Dairy", "Dry Grocery",],
              "allowKeywords": ["tide"],
              /* nothing blocked yet */
              "blockKeywords": [],
            }
            """);

        var rules = ClipRulesStore.Load(_path)!;

        CollectionAssert.AreEqual(new[] { "Dairy", "Dry Grocery" }, rules.Departments.ToArray());
        CollectionAssert.AreEqual(new[] { "tide" }, rules.AllowKeywords.ToArray());
        Assert.AreEqual(0, rules.BlockKeywords.Count);
    }

    [TestMethod]
    public void InvalidJson_Loaded_ThrowsFormatExceptionNamingThePath()
    {
        File.WriteAllText(_path, "{ not json");

        var ex = Assert.ThrowsExactly<FormatException>(() => ClipRulesStore.Load(_path));

        StringAssert.StartsWith(ex.Message, $"Could not read clip rules at {_path}: ");
    }

    [TestMethod]
    public void CouponDataPath_DefaultPathFor_IsRulesJsonBesideIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "somewhere");

        var rulesPath = ClipRulesStore.DefaultPathFor(Path.Combine(dir, "coupons.json"));

        Assert.AreEqual(Path.Combine(dir, "rules.json"), rulesPath);
    }
}
