using CouponORama.Core.Savings;

namespace CouponORama.Tests;

[TestClass]
public class CsvTests
{
    [TestMethod]
    public void PlainAndSpecialFields_Line_QuotesOnlyWhenNeeded()
    {
        Assert.AreEqual("a,\"b,c\",\"d\"\"e\",\"f\ng\",h", Csv.Line(["a", "b,c", "d\"e", "f\ng", "h"]));
    }

    [TestMethod]
    public void QuotedCommaAndDoubledQuote_Parse_ReadsFields()
    {
        var rows = Csv.Parse("a,\"b,c\",\"d\"\"e\"\n");

        CollectionAssert.AreEqual(new[] { "a", "b,c", "d\"e" }, rows.Single());
    }

    [TestMethod]
    public void NewlineInsideQuotes_Parse_StaysInField()
    {
        var rows = Csv.Parse("x,\"line1\nline2\"\ny,z\n");

        Assert.HasCount(2, rows);
        Assert.AreEqual("line1\nline2", rows[0][1]);
    }

    [TestMethod]
    public void CrLfLineEndings_Parse_DropsTheCarriageReturn()
    {
        var rows = Csv.Parse("a,b\r\nc,d\r\n");

        Assert.HasCount(2, rows);
        CollectionAssert.AreEqual(new[] { "a", "b" }, rows[0]);
        CollectionAssert.AreEqual(new[] { "c", "d" }, rows[1]);
    }
}
