using FluentAssertions;
using Microsoft.Extensions.Options;
using SPC.API.Services;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Errors;

namespace SPC.Tests.Unit;

public sealed class CreditNotePdfServiceTests
{
    private static CreditNotePdfService CreateService() => new(Options.Create(new CompanyPrintOptions()));

    internal static FiscalDocumentData SampleCreditNote(string letter = "A", string? cae = "71234567890123") =>
        FiscalDocumentLayoutTests.SampleInvoice(letter, letter == "A" ? 3 : 8, cae: cae, title: "NOTA DE CREDITO") with
        {
            DeliveryNoteReference = "A 0004-00000999",
            ReferenceLabel = "Factura:"
        };

    [Fact]
    public void CreditNoteAIsOriginalAndDuplicateWithTitleCodeAndInvoiceReference()
    {
        var bytes = CreateService().Create(SampleCreditNote("A"));

        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("NOTA DE CREDITO").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain("Código 03");
        text.Should().Contain("Factura:").And.Contain("A 0004-00000999").And.NotContain("Remito:");
        text.Should().Contain("I.V.A. 21%:").And.Contain("214,20").And.Contain("1.234,56");
        text.Should().Contain("C.A.E: 71234567890123").And.Contain("Fecha Vencimiento C.A.E: 03/01/2027");
    }

    [Fact]
    public void CreditNoteBUsesCode08AndPrintsTheContainedVat()
    {
        var text = PdfTextExtractor.Extract(CreateService().Create(SampleCreditNote("B")));

        text.Should().Contain("Código 08").And.Contain("IVA Contenido: $ 214,26").And.NotContain("I.V.A. 21%:");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void PrintsSpanishAndArgentineFormatsWhateverTheHostCulture(string hostCulture)
    {
        var text = DeliveryNotePdfTests.WithCulture(hostCulture, () => PdfTextExtractor.Extract(CreateService().Create(SampleCreditNote())));

        text.Should().Contain("Fecha: 05/03/2026").And.Contain("1.234,56");
        text.Should().NotContain("3/5/2026").And.NotContain("1,234.56");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RefusesToPrintACreditNoteWithoutCae(string? cae)
    {
        var act = () => CreateService().Create(SampleCreditNote(cae: cae));

        var exception = act.Should().Throw<CreditNotePrintRequiresCaeException>().Which;
        exception.Message.Should().Be("No se puede imprimir la nota de crédito: no tiene CAE.");
        exception.Code.Should().Be("credit_notes.print_requires_cae").And.Be(BusinessErrorCodes.CreditNotePrintRequiresCae);
    }
}
