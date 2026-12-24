using FluentAssertions;
using SPC.API.Contracts.Payments;
using SPC.Shared.Models;
using SPC.Shared.Settlement;

namespace SPC.Tests.Unit;

/// <summary>
/// S1 (polish, T4): the Spanish description of a receivable document is built from the same parts the API sends,
/// so both come from one dispatch; an unknown document is marked with null everywhere.
/// </summary>
public class ReceivableDocumentPartsTests
{
    [Fact]
    public void Description_IsBuiltFromThePartsOfEachDocumentKind()
    {
        ReceivableDocumentParts.Invoice("A", 2, 9992).Description().Should().Be("Factura A 0002-00009992");
        ReceivableDocumentParts.DebitNote(VoucherType.DebitNoteB, 2, 15).Description().Should().Be("Nota de Débito B 0002-00000015");
        ReceivableDocumentParts.Quote(142303).Description().Should().Be("Presupuesto 142303");
        ReceivableDocumentParts.InternalDebitNote(VoucherType.InvoiceA, 77).Description().Should().Be("NDI A 77");
    }

    [Fact]
    public void Description_WithoutLetter_OmitsIt()
    {
        ReceivableDocumentParts.DebitNote(VoucherType.Quote, 1, 3).Description().Should().Be("Nota de Débito 0001-00000003");
        ReceivableDocumentParts.InternalDebitNote(VoucherType.Quote, 5).Description().Should().Be("NDI 5");
    }

    [Fact]
    public void For_AllocationWithoutItsDocument_IsNull()
    {
        ReceivableDocumentParts.For(new PaymentAllocation { DocumentKind = AllocatableDocumentKind.Invoice }).Should().BeNull();
    }

    [Fact]
    public void UnknownDocumentTypeCode_IsNullInTheResponses()
    {
        new PaymentAllocationResponse().DocumentTypeCode.Should().BeNull();
        new ReceivableDocumentResponse().DocumentTypeCode.Should().BeNull();
    }
}
