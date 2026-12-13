using System.Net;
using CouponORama.Core.Meijer;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerClientReceiptsTests
{
    private const string ListPath = "/digital/receipts/v1/receipts";
    private const string ImageUrlPath = "/digital/receipts/v1/receipts/R-1/imageUrl";
    private const string PdfPath = "/DigitalReceipt/20261120/guid/meijer_digital_receipt.pdf";
    private const string PdfUrl = "https://static.meijer.com" + PdfPath;

    private static byte[] SamplePdf()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Courier);
        var page = builder.AddPage(612, 792);
        var y = 760.0;
        foreach (var line in ReceiptParserTests.Sample().Split('\n'))
        {
            if (line.Length > 0) page.AddText(line.TrimEnd('\r'), 8, new UglyToad.PdfPig.Core.PdfPoint(20, y), font);
            y -= 10;
        }
        return builder.Build();
    }

    [TestMethod]
    public async Task ListRequest_Sent_HasPathHeadersAndSinceFilter()
    {
        var fake = new MeijerApiFake().WithToken().RespondJson(ListPath, """
            [{"receiptId":"R-new","transactionDate":"2026-11-20T09:41:07-05:00"},
             {"receiptId":"R-old","transactionDate":"2026-10-01T09:41:07-04:00"}]
            """);

        var ids = await fake.CreateClient().ListReceiptIdsAsync(new DateOnly(2026, 10, 27));

        CollectionAssert.AreEqual(new[] { "R-new" }, ids.ToList());
        var request = fake.To(ListPath).Single();
        Assert.AreEqual(HttpMethod.Get, request.Method);
        Assert.AreEqual("api.meijer.com", request.Uri.Host);
        StringAssert.Contains(request.Uri.Query, "after=2026-10-27T00:00:00.000Z");
        StringAssert.Contains(request.Uri.Query, "maxResults=100");
        Assert.AreEqual("Bearer token-1", request.Header("Authorization"));
        Assert.AreEqual("test-key", request.Header("Ocp-Apim-Subscription-Key"));
        StringAssert.Contains(request.Header("Accept"), "application/vnd.meijer.digital.receipts.receiptcollection+json");
        Assert.AreEqual("web", request.Header("x-meijer-app-name"));
    }

    [TestMethod]
    public async Task OneReceipt_Fetched_IsParsedAndPdfRequestCarriesNoCredentials()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(ImageUrlPath, $$"""{"receiptUrl":"{{PdfUrl}}"}""")
            .RespondBytes(PdfPath, SamplePdf());

        var receipt = await fake.CreateClient().GetReceiptAsync("R-1");

        Assert.AreEqual(new DateOnly(2026, 11, 20), receipt.Date);
        Assert.AreEqual(999, receipt.StoreNumber);
        Assert.HasCount(5, receipt.Items);
        CollectionAssert.AreEqual(new[] { 5.00m }, receipt.MperksSavings.ToList());

        var imageRequest = fake.To(ImageUrlPath).Single();
        StringAssert.Contains(imageRequest.Uri.Query, "receiptFormat=pdf");
        StringAssert.Contains(imageRequest.Header("Accept"), "application/vnd.meijer.digital.receipts.receiptimageurl+json");

        var pdfRequest = fake.To(PdfPath).Single();
        Assert.IsNull(pdfRequest.Header("Authorization"));
        Assert.IsNull(pdfRequest.Header("Cookie"));
        Assert.IsNull(pdfRequest.Header("Ocp-Apim-Subscription-Key"));
    }

    [TestMethod]
    public async Task ServerError_OnList_ThrowsMeijerApiException()
    {
        var fake = new MeijerApiFake().WithToken().Respond(ListPath, HttpStatusCode.InternalServerError, "oops");

        await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().ListReceiptIdsAsync(new DateOnly(2026, 10, 27)));
    }

    [TestMethod]
    public async Task ServerError_OnPdfDownload_ThrowsMeijerApiException()
    {
        var fake = new MeijerApiFake().WithToken()
            .RespondJson(ImageUrlPath, $$"""{"receiptUrl":"{{PdfUrl}}"}""")
            .Respond(PdfPath, HttpStatusCode.InternalServerError, "oops");

        await Assert.ThrowsExactlyAsync<MeijerApiException>(() => fake.CreateClient().GetReceiptAsync("R-1"));
    }
}
