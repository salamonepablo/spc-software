using FluentAssertions;
using Microsoft.Extensions.Options;
using SPC.API.Services;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Errors;

namespace SPC.Tests.Unit;

public sealed class DebitNotePdfServiceTests
{
    private static DebitNotePdfService CreateService() => new(Options.Create(new CompanyPrintOptions()));

    internal static FiscalDocumentData SampleDebitNote(string letter = "A", string? cae = "71234567890123") =>
        FiscalDocumentLayoutTests.SampleInvoice(letter, letter == "A" ? 2 : 7, cae: cae, title: "NOTA DE DEBITO") with
        {
            DeliveryNoteReference = "0002-00000077"
        };

    [Fact]
    public void DebitNoteAIsOriginalAndDuplicateWithTitleCodeAndDeliveryNoteReference()
    {
        var bytes = CreateService().Create(SampleDebitNote("A"));

        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("NOTA DE DEBITO").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain("Código 02");
        text.Should().Contain("Remito:").And.Contain("0002-00000077").And.NotContain("Factura:");
        text.Should().Contain("I.V.A. 21%:").And.Contain("214,20").And.Contain("1.234,56");
        text.Should().Contain("C.A.E: 71234567890123").And.Contain("Fecha Vencimiento C.A.E: 03/01/2027");
    }

    [Fact]
    public void DebitNoteBUsesCode08AndPrintsTheContainedVat()
    {
        var text = PdfTextExtractor.Extract(CreateService().Create(SampleDebitNote("B")));

        text.Should().Contain("Código 07").And.Contain("IVA Contenido: $ 214,26").And.NotContain("I.V.A. 21%:");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void PrintsSpanishAndArgentineFormatsWhateverTheHostCulture(string hostCulture)
    {
        var text = DeliveryNotePdfTests.WithCulture(hostCulture, () => PdfTextExtractor.Extract(CreateService().Create(SampleDebitNote())));

        text.Should().Contain("Fecha: 05/03/2026").And.Contain("1.234,56");
        text.Should().NotContain("3/5/2026").And.NotContain("1,234.56");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RefusesToPrintADebitNoteWithoutCae(string? cae)
    {
        var act = () => CreateService().Create(SampleDebitNote(cae: cae));

        var exception = act.Should().Throw<DebitNotePrintRequiresCaeException>().Which;
        exception.Message.Should().Be("No se puede imprimir la nota de débito: no tiene CAE.");
        exception.Code.Should().Be("debit_notes.print_requires_cae").And.Be(BusinessErrorCodes.DebitNotePrintRequiresCae);
    }
}
