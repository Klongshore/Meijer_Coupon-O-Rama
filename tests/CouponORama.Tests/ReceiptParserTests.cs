using CouponORama.Core.Savings;

namespace CouponORama.Tests;

[TestClass]
public class ReceiptParserTests
{
    internal static string Sample() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "receipt-sample.txt"));

    [TestMethod]
    public void Sample_Parsed_GivesDateStoreItemsAndSavings()
    {
        var receipt = ReceiptParser.Parse("R-1", Sample());

        Assert.AreEqual(new DateOnly(2026, 11, 20), receipt.Date);
        Assert.AreEqual(999, receipt.StoreNumber);
        CollectionAssert.AreEqual(
            new[] { "MEIJER JUICE", "SUNBEAM BREAD", "MILK", "BAKING CHIPS", "JIF" }, receipt.Items.Select(i => i.Name).ToList());
        CollectionAssert.AreEqual(
            new[] { "71928373565", "7130104737", "7055400252", "2800030397", "5150072001" }, receipt.Items.Select(i => i.Upc).ToList());
        CollectionAssert.AreEqual(new[] { 5.00m }, receipt.MperksSavings.ToList());
    }

    [TestMethod]
    public void TwoOfferPairs_Parsed_GivesBothAmountsInOrder()
    {
        var text = "11/20/26\n  mPerks Offer\n => 5.00 off     -5.00\n  mPerks Offer\n => 1.25 off     -1.25\n";

        CollectionAssert.AreEqual(new[] { 5.00m, 1.25m }, ReceiptParser.Parse("R", text).MperksSavings.ToList());
    }

    [TestMethod]
    public void NoOfferLines_Parsed_GivesNoSavings()
    {
        Assert.IsEmpty(ReceiptParser.Parse("R", "11/20/26\n71928373565     MILK    2.99  F\n").MperksSavings);
    }

    [TestMethod]
    public void WasNowAndMultiplierLines_Parsed_AreNotItems()
    {
        var receipt = ReceiptParser.Parse("R", Sample());

        Assert.IsFalse(receipt.Items.Any(i => i.Name.Contains("was") || i.Name.Contains('@')));
        Assert.HasCount(5, receipt.Items);
    }

    [TestMethod]
    public void NoDate_Parsed_ThrowsFormatException()
    {
        var ex = Assert.ThrowsExactly<FormatException>(() => ReceiptParser.Parse("R-9", "nothing here"));

        Assert.AreEqual("Receipt R-9: no date found.", ex.Message);
    }

    [TestMethod]
    public void NoStampButHashLine_Parsed_UsesHashStore()
    {
        Assert.AreEqual(999, ReceiptParser.Parse("R", "  1234 Road - #999\n11/20/26\n").StoreNumber);
    }
}
