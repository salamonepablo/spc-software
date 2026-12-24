using SPC.Shared.Models;

namespace SPC.Shared.Settlement;

/// <summary>
/// Stable document type codes sent by the API next to the Spanish description, so clients can name the document in
/// the user's language. Codes are lower snake case and never change once published. Every code has a translated name
/// in the Web resources: <c>invoice</c>, <c>debit_note</c>, <c>credit_note</c>, <c>quote</c>, <c>internal_debit_note</c>,
/// <c>delivery_note</c> and <c>payment</c>. The receivable documents (<see cref="ReceivableDocumentParts"/>) only
/// produce the first, second, fourth and fifth; the others are named by the screens that show those documents.
/// </summary>
public static class DocumentTypeCodes
{
    public const string Invoice = "invoice";
    public const string DebitNote = "debit_note";
    public const string CreditNote = "credit_note";
    public const string Quote = "quote";
    public const string InternalDebitNote = "internal_debit_note";
    public const string DeliveryNote = "delivery_note";
    public const string Payment = "payment";
}

/// <summary>
/// Structured identity of a receivable document: type code, letter (A/B when the voucher has one), point of sale
/// (only for fiscal vouchers) and number. It is the single source of both the structured fields and the Spanish
/// description (<see cref="Description"/>) the API sends, so they cannot disagree.
/// </summary>
public sealed record ReceivableDocumentParts(string TypeCode, string? Letter, int? PointOfSale, long Number)
{
    /// <summary>The letter of an invoice is stored in its own text column (<c>InvoiceType</c>), not in a voucher type.</summary>
    public static ReceivableDocumentParts Invoice(string invoiceType, int pointOfSale, long number) =>
        new(DocumentTypeCodes.Invoice, string.IsNullOrWhiteSpace(invoiceType) ? null : invoiceType, pointOfSale, number);

    /// <summary>The letter of a debit note (fiscal or internal) comes from its <see cref="VoucherType"/>.</summary>
    public static ReceivableDocumentParts DebitNote(VoucherType voucherType, int pointOfSale, long number) =>
        new(DocumentTypeCodes.DebitNote, LetterOf(voucherType), pointOfSale, number);

    public static ReceivableDocumentParts Quote(long number) => new(DocumentTypeCodes.Quote, null, null, number);

    public static ReceivableDocumentParts InternalDebitNote(VoucherType voucherType, long number) =>
        new(DocumentTypeCodes.InternalDebitNote, LetterOf(voucherType), null, number);

    /// <summary>Parts of the document an allocation points to (its navigation property must be loaded).</summary>
    public static ReceivableDocumentParts? For(PaymentAllocation allocation) => allocation.DocumentKind switch
    {
        AllocatableDocumentKind.Invoice when allocation.Invoice != null =>
            Invoice(allocation.Invoice.InvoiceType, allocation.Invoice.PointOfSale, allocation.Invoice.InvoiceNumber),
        AllocatableDocumentKind.DebitNote when allocation.DebitNote != null =>
            DebitNote(allocation.DebitNote.VoucherType, allocation.DebitNote.PointOfSale, allocation.DebitNote.DebitNoteNumber),
        AllocatableDocumentKind.Quote when allocation.Quote != null => Quote(allocation.Quote.QuoteNumber),
        AllocatableDocumentKind.InternalDebitNote when allocation.InternalDebitNote != null =>
            InternalDebitNote(allocation.InternalDebitNote.VoucherType, allocation.InternalDebitNote.InternalDebitNumber),
        _ => null
    };

    /// <summary>
    /// Spanish description printed on the documents and sent as fallback text: "Factura A 0002-00009992",
    /// "Nota de Débito B 0002-00000015", "Presupuesto 142303", "NDI A 77".
    /// </summary>
    public string Description()
    {
        var prefix = TypeCode switch
        {
            DocumentTypeCodes.Invoice => "Factura",
            DocumentTypeCodes.DebitNote => "Nota de Débito",
            DocumentTypeCodes.Quote => "Presupuesto",
            DocumentTypeCodes.InternalDebitNote => "NDI",
            _ => ""
        };
        var number = PointOfSale.HasValue ? $"{PointOfSale.Value:D4}-{Number:D8}" : Number.ToString();
        return string.IsNullOrEmpty(Letter) ? $"{prefix} {number}" : $"{prefix} {Letter} {number}";
    }

    private static string? LetterOf(VoucherType voucherType) => voucherType switch
    {
        VoucherType.InvoiceA or VoucherType.DebitNoteA or VoucherType.CreditNoteA => "A",
        VoucherType.InvoiceB or VoucherType.DebitNoteB or VoucherType.CreditNoteB => "B",
        _ => null
    };
}
