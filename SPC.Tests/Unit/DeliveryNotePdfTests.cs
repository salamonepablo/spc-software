using System.Globalization;
using FluentAssertions;
using SPC.API.Contracts.DeliveryNotes;
using SPC.API.Services;

namespace SPC.Tests.Unit;

public sealed class DeliveryNotePdfTests
{
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void PrintsSpanishLabelsAndArgentineFormatsWhateverTheHostCulture(string hostCulture)
    {
        var note = new DeliveryNoteDetailResponse
        {
            Id = 1, BranchId = 1, PointOfSale = 2, DeliveryNoteNumber = 42, DeliveryNoteDate = new DateTime(2026, 3, 5),
            CustomerId = 2, CustomerName = "Acme", BranchName = "Central",
            Details = [new() { ProductId = 5, ProductCode = "B1", ProductDescription = "Battery", Quantity = 1234.5m }]
        };

        var text = WithCulture(hostCulture, () => PdfTextExtractor.Extract(new DeliveryNotePdfService().Create(note)));

        text.Should().Contain("REMITO").And.Contain("Fecha:").And.Contain("Cantidad").And.Contain("Firma y aclaración");
        text.Should().Contain("05/03/2026").And.Contain("0002-00000042").And.Contain("1234,5");
        text.Should().NotContain("3/5/2026").And.NotContain("05.03.2026").And.NotContain("1234.5");
    }

    internal static T WithCulture<T>(string name, Func<T> action)
    {
        var thread = Thread.CurrentThread;
        var (culture, uiCulture) = (thread.CurrentCulture, thread.CurrentUICulture);
        var (defaultCulture, defaultUiCulture) = (CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);
        try
        {
            var host = CultureInfo.GetCultureInfo(name);
            thread.CurrentCulture = thread.CurrentUICulture = host;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = host;
            return action();
        }
        finally
        {
            thread.CurrentCulture = culture;
            thread.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUiCulture;
        }
    }
}
