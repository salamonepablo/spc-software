extern alias SPCWEB;

using FluentAssertions;
using IApiService = SPCWEB::SPC.Web.Services.IApiService;
using PrintRoutes = SPCWEB::SPC.Web.Security.PrintRoutes;

namespace SPC.Tests.Unit;

/// <summary>
/// The browser never calls the API directly (S5): PDF links are Web routes that require the cookie session.
/// </summary>
public sealed class DeliveryNoteApiServiceTests
{
    [Fact]
    public void ApiServiceNoLongerBuildsApiAbsolutePdfUrls()
    {
        typeof(IApiService).GetMethods().Select(m => m.Name).Should()
            .NotContain(["GetDeliveryNotePdfUrl", "GetPaymentReceiptPdfUrl"]);
    }

    [Fact]
    public void PdfLinksPointToTheWebPrintProxy()
    {
        PrintRoutes.DeliveryNote(42).Should().StartWith("/print/");
        PrintRoutes.PaymentReceipt(7, "Official", download: true).Should().StartWith("/print/");
    }
}
