using FluentAssertions;
using Microsoft.Extensions.Options;
using SPC.API.Services;
using SPC.API.Services.FiscalDocumentPdf;

namespace SPC.Tests.Unit;

public sealed class QuotePdfServiceTests
{
    private static QuotePdfService CreateService() => new(Options.Create(new CompanyPrintOptions()));

    internal static FiscalDocumentData SampleQuote(int lineCount = 2) => new()
    {
        Title = "PRESUPUESTO",
        IsFiscal = false,
        Letter = "X",
        AfipCode = 0,
        PointOfSale = 0,
        Number = 57,
        Date = new DateTime(2026, 3, 5),
        Customer = FiscalDocumentCustomer.FromStored("Baterías Sur SRL", "30712345678", "Mitre 100", "Quilmes", "4200-0000", "Responsable Inscripto", "RI"),
        Clarification = "Validez 10 días",
        Lines = Enumerable.Range(1, lineCount)
            .Select(index => new FiscalDocumentLine(2m, $"Producto {index}", 1000m, 2000m, "UN")).ToList(),
        Totals = new FiscalDocumentTotals(Subtotal: 4000m, VatPercent: 0m, VatAmount: 0m, IncludedVat: 0m, IibbPercent: 0m, IibbAmount: 0m, Total: 4000m)
    };

    [Fact]
    public void QuoteIsOriginalAndDuplicateWithoutFiscalBlocks()
    {
        var bytes = CreateService().Create(SampleQuote());

        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("PRESUPUESTO").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain("N°: 00000057");
        text.Should().Contain("Fecha: 05/03/2026").And.Contain("Baterías Sur SRL").And.Contain("Producto 1").And.Contain("UN");
        text.Should().Contain("TOTAL:").And.Contain("4.000,00").And.Contain("2.000,00").And.Contain("Documento no válido como Factura");
        text.Should().NotContain("Código").And.NotContain("C.A.E").And.NotContain("I.V.A. 21%").And.NotContain("Sub Total:")
            .And.NotContain("Régimen de Transparencia").And.NotContain("C.U.I.T N° 30-70843254-3").And.NotContain("Condiciones de Venta:");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void PrintsSpanishAndArgentineFormatsWhateverTheHostCulture(string hostCulture)
    {
        var text = DeliveryNotePdfTests.WithCulture(hostCulture, () => PdfTextExtractor.Extract(CreateService().Create(SampleQuote())));

        text.Should().Contain("Fecha: 05/03/2026").And.Contain("4.000,00");
        text.Should().NotContain("3/5/2026").And.NotContain("4,000.00");
    }

    [Fact]
    public void QuoteIsAlwaysPrintableAndManyLinesProduceMorePagesPerCopy()
    {
        var bytes = CreateService().Create(SampleQuote(FiscalDocumentLayout.RowsPerPage + 1));

        PdfTextExtractor.PageCount(bytes).Should().Be(4);
    }
}
