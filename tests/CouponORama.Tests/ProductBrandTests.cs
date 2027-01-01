using CouponORama.Core.Rules;

namespace CouponORama.Tests;

[TestClass]
public class ProductBrandTests
{
    [TestMethod]
    [DataRow("Sunbeam Giant White Bread, 22 oz.", "Sunbeam", false, "Giant White Bread, 22 oz.")]
    [DataRow("meijer Heavy Whipping Cream", "Meijer", true, "Heavy Whipping Cream")]
    [DataRow("Meijer Gold Coffee", "Meijer Gold", true, "Coffee")]
    [DataRow("Tide, Pods", "Tide", false, "Pods")]
    public void ProductName_BrandRead_SplitsBrandFromRest(string name, string brand, bool isStoreBrand, string rest)
    {
        Assert.AreEqual(new ProductBrand(brand, isStoreBrand, rest), ProductBrand.Of(name, ClipRules.DefaultStoreBrands));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(", Pods")]
    public void NameWithoutUsableFirstWord_BrandRead_IsNull(string name)
    {
        Assert.IsNull(ProductBrand.Of(name, ClipRules.DefaultStoreBrands));
    }
}
