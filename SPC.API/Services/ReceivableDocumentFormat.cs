using SPC.Shared.Models;

namespace SPC.API.Services;

/// <summary>
/// Shared parsing and user-facing descriptions for receivable documents.
/// </summary>
public static class ReceivableDocumentFormat
{
    public static bool TryParseKind(string? value, out AllocatableDocumentKind kind)
    {
        kind = default;
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || !char.IsLetter(normalized[0]))
            return false;

        return Enum.TryParse(normalized, ignoreCase: true, out kind) && Enum.IsDefined(kind);
    }

    public static string Invoice(string invoiceType, int pointOfSale, long number) =>
        $"Factura {invoiceType} {pointOfSale:D4}-{number:D8}";

    public static string DebitNote(VoucherType voucherType, int pointOfSale, long number) =>
        WithLetter("Nota de Débito", voucherType, $"{pointOfSale:D4}-{number:D8}");

    public static string Quote(long number) => $"Presupuesto {number}";

    public static string InternalDebitNote(VoucherType voucherType, long number) =>
        WithLetter("NDI", voucherType, number.ToString());

    public static string For(PaymentAllocation allocation) => allocation.DocumentKind switch
    {
        AllocatableDocumentKind.Invoice when allocation.Invoice != null =>
            Invoice(allocation.Invoice.InvoiceType, allocation.Invoice.PointOfSale, allocation.Invoice.InvoiceNumber),
        AllocatableDocumentKind.DebitNote when allocation.DebitNote != null =>
            DebitNote(allocation.DebitNote.VoucherType, allocation.DebitNote.PointOfSale, allocation.DebitNote.DebitNoteNumber),
        AllocatableDocumentKind.Quote when allocation.Quote != null =>
            Quote(allocation.Quote.QuoteNumber),
        AllocatableDocumentKind.InternalDebitNote when allocation.InternalDebitNote != null =>
            InternalDebitNote(allocation.InternalDebitNote.VoucherType, allocation.InternalDebitNote.InternalDebitNumber),
        _ => ""
    };

    private static string WithLetter(string prefix, VoucherType voucherType, string number)
    {
        var letter = Letter(voucherType);
        return letter == null ? $"{prefix} {number}" : $"{prefix} {letter} {number}";
    }

    private static string? Letter(VoucherType voucherType) => voucherType switch
    {
        VoucherType.InvoiceA or VoucherType.DebitNoteA or VoucherType.CreditNoteA => "A",
        VoucherType.InvoiceB or VoucherType.DebitNoteB or VoucherType.CreditNoteB => "B",
        _ => null
    };
}
