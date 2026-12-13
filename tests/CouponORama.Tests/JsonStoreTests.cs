using CouponORama.Core.Models;
using CouponORama.Core.Storage;

namespace CouponORama.Tests;

[TestClass]
public class JsonStoreTests
{
    private string _path = "";

    [TestInitialize]
    public void CreateTempPath() => _path = Path.Combine(Path.GetTempPath(), $"coupons-{Guid.NewGuid():N}.json");

    [TestCleanup]
    public void DeleteTempFile() => File.Delete(_path);

    [TestMethod]
    public void SavedCoupons_Loaded_RoundTripEveryFieldIncludingDepartments()
    {
        var original = new Coupon
        {
            Id = "12345", Title = "Milk", Description = "Any gallon", Departments = ["Dairy", "In Ad"],
            DiscountType = DiscountType.PercentOff, Value = 20m, Manufacturer = true,
            StartsOn = new DateOnly(2026, 10, 1), ExpiresOn = new DateOnly(2026, 10, 31),
            Clipped = true, Clippable = false, Hidden = true,
        };

        JsonStore.SaveCoupons(_path, [original]);
        var loaded = JsonStore.LoadCoupons(_path).Single();

        Assert.AreEqual(original with { Departments = [] }, loaded with { Departments = [] });
        CollectionAssert.AreEqual(original.Departments.ToList(), loaded.Departments.ToList());
    }

    [TestMethod]
    public void SavedCoupons_WrittenToFile_StoreDiscountTypeAsName()
    {
        JsonStore.SaveCoupons(_path, [new Coupon
        {
            Id = "1", Title = "T", DiscountType = DiscountType.PercentOff, Value = 5m,
        }]);

        StringAssert.Contains(File.ReadAllText(_path), "\"PercentOff\"");
    }

    [TestMethod]
    public void UnorderedCoupons_Saved_AreWrittenSortedById()
    {
        JsonStore.SaveCoupons(_path, [
            new Coupon { Id = "B", Title = "T", Value = 1m },
            new Coupon { Id = "A", Title = "T", Value = 1m },
        ]);

        CollectionAssert.AreEqual(new[] { "A", "B" }, JsonStore.LoadCoupons(_path).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public void MissingFile_Loaded_ReturnsEmpty()
    {
        Assert.IsEmpty(JsonStore.LoadCoupons(_path));
    }

    [TestMethod]
    public void CorruptFile_Loaded_ThrowsClearError()
    {
        File.WriteAllText(_path, "[{\"id\": \"A\", ");

        var ex = Assert.ThrowsExactly<FormatException>(() => JsonStore.LoadCoupons(_path));

        StringAssert.Contains(ex.Message, _path);
        StringAssert.Contains(ex.Message, "not valid JSON");
    }

    [TestMethod]
    public void NullEntry_Loaded_ThrowsClearError()
    {
        File.WriteAllText(_path, "[null]");

        Assert.ThrowsExactly<FormatException>(() => JsonStore.LoadCoupons(_path));
    }
}
