using FluentAssertions;
using Microsoft.Extensions.Options;
using SPC.API.Services;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Errors;

namespace SPC.Tests.Unit;

public sealed class InvoicePdfServiceTests
{
    private static InvoicePdfService CreateService() => new(Options.Create(new CompanyPrintOptions()));

    [Fact]
    public void InvoiceAIsOriginalAndDuplicateWithLegacyTextsAndAmounts()
    {
        var bytes = CreateService().Create(FiscalDocumentLayoutTests.SampleInvoice("A", 1, iibb: 30.60m));

        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("FACTURA").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain("Código 01");
        text.Should().Contain("N°: 0004-00001234").And.Contain("Fecha: 05/03/2026").And.Contain("QUILPLAC S.A.");
        text.Should().Contain("Baterías Sur SRL").And.Contain("30-71234567-8").And.Contain("Producto 1");
        text.Should().Contain("1.234,56").And.Contain("I.V.A. 21%:").And.Contain("214,20").And.Contain("Per.IIBB: 3%:");
        text.Should().Contain("C.A.E: 71234567890123").And.Contain("Fecha Vencimiento C.A.E: 03/01/2027");
    }

    [Fact]
    public void InvoiceBPrintsTheTransparencyLegendAndConsumerFinalLegend()
    {
        var bytes = CreateService().Create(FiscalDocumentLayoutTests.SampleInvoice("B", 6, consumerFinal: true));

        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("Código 06").And.Contain("Régimen de Transparencia Fiscal al Consumidor (Ley 27.743)").And.Contain("IVA Contenido: $ 214,26");
        text.Should().Contain("Orientación al Consumidor Provincia de Buenos Aires 148").And.NotContain("I.V.A. 21%:");
    }

    [Fact]
    public void ManyLinesProduceMorePagesPerCopy()
    {
        var bytes = CreateService().Create(FiscalDocumentLayoutTests.SampleInvoice(lineCount: FiscalDocumentLayout.RowsPerPage + 1));

        PdfTextExtractor.PageCount(bytes).Should().Be(4);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void PrintsSpanishAndArgentineFormatsWhateverTheHostCulture(string hostCulture)
    {
        var text = DeliveryNotePdfTests.WithCulture(hostCulture, () =>
            PdfTextExtractor.Extract(CreateService().Create(FiscalDocumentLayoutTests.SampleInvoice())));

        text.Should().Contain("Fecha: 05/03/2026").And.Contain("1.234,56");
        text.Should().NotContain("3/5/2026").And.NotContain("1,234.56");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RefusesToPrintAnInvoiceWithoutCae(string? cae)
    {
        var act = () => CreateService().Create(FiscalDocumentLayoutTests.SampleInvoice(cae: cae));

        var exception = act.Should().Throw<InvoicePrintRequiresCaeException>().Which;
        exception.Message.Should().Be("No se puede imprimir la factura: no tiene CAE.");
        exception.Code.Should().Be("invoices.print_requires_cae").And.Be(BusinessErrorCodes.InvoicePrintRequiresCae);
    }
}

public sealed class FiscalDocumentQrModulesTests
{
    [Fact]
    public void QrModulesAreSquareAndStartWithTheFinderPattern()
    {
        var url = AfipQrPayload.BuildUrl("30-70843254-3", 4, 6, 1234, new DateTime(2026, 3, 5), 1234.56m, "71234567890123");

        var modules = FiscalDocumentPdfRenderer.CreateQrModules(url);

        modules.Length.Should().BeGreaterThan(21);
        modules.Should().OnlyContain(row => row.Length == modules.Length);
        for (var index = 0; index < 7; index++)
            (modules[0][index] && modules[6][index] && modules[index][0] && modules[index][6]).Should().BeTrue();
        modules[1][1].Should().BeFalse();
        modules[3][3].Should().BeTrue();
    }
}
