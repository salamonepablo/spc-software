using SPC.Shared.Models;

namespace SPC.Shared.Settlement;

/// <summary>
/// Stable document type codes sent by the API next to the Spanish description, so clients can name the document in
/// the user's language. Codes are lower snake case and never change once published.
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

    public static string For(AllocatableDocumentKind kind) => kind switch
    {
        AllocatableDocumentKind.Invoice => Invoice,
        AllocatableDocumentKind.DebitNote => DebitNote,
        AllocatableDocumentKind.Quote => Quote,
        AllocatableDocumentKind.InternalDebitNote => InternalDebitNote,
        _ => ""
    };
}

/// <summary>
/// Structured identity of a receivable document: type code, letter (A/B when the voucher has one), point of sale
/// (only for fiscal vouchers) and number.
/// </summary>
public sealed record ReceivableDocumentParts(string TypeCode, string? Letter, int? PointOfSale, long Number)
{
    public static ReceivableDocumentParts Invoice(string invoiceType, int pointOfSale, long number) =>
        new(DocumentTypeCodes.Invoice, string.IsNullOrWhiteSpace(invoiceType) ? null : invoiceType, pointOfSale, number);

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

    private static string? LetterOf(VoucherType voucherType) => voucherType switch
    {
        VoucherType.InvoiceA or VoucherType.DebitNoteA or VoucherType.CreditNoteA => "A",
        VoucherType.InvoiceB or VoucherType.DebitNoteB or VoucherType.CreditNoteB => "B",
        _ => null
    };
}
