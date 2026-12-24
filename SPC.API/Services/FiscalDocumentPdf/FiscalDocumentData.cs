using System.Globalization;
using SPC.Shared.Formatting;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>Customer block of a fiscal document (legacy FormImpriir "Señor(es)" box).</summary>
public sealed record FiscalDocumentCustomer(
    string Name,
    string? TaxId,
    string TaxIdLabel,
    string? Address,
    string? City,
    string? Phone,
    string? VatCondition,
    bool IsConsumerFinal,
    bool IsMonotributo = false)
{
    public const string CuitLabel = "C.U.I.T N°:";
    public const string DniLabel = "D.N.I N°:";

    /// <summary>
    /// Builds the block from the stored customer data: an 11-digit tax id prints as CUIT, a shorter one as DNI,
    /// both as stored (S7: buyer document type 99/80/96 is out of scope until ARCA).
    /// </summary>
    public static FiscalDocumentCustomer FromStored(
        string name, string? storedTaxId, string? address, string? city, string? phone, string? vatCondition, string? vatConditionCode)
    {
        var digits = new string((storedTaxId ?? "").Where(char.IsDigit).ToArray());
        var isDni = digits.Length > 0 && digits.Length < 11;
        var taxId = isDni ? digits : TaxIdFormat.Format(storedTaxId);
        var consumerFinal = string.Equals(vatConditionCode?.Trim(), "CF", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name?.Trim(), "CONSUMIDOR FINAL", StringComparison.OrdinalIgnoreCase);
        var monotributo = string.Equals(vatConditionCode?.Trim(), "MO", StringComparison.OrdinalIgnoreCase)
            || (vatCondition ?? "").Trim().StartsWith("Monotribut", StringComparison.OrdinalIgnoreCase);
        return new FiscalDocumentCustomer(name ?? "", taxId, isDni ? DniLabel : CuitLabel, address, city, phone, vatCondition, consumerFinal, monotributo);
    }
}

/// <summary>One printed line: quantity, description, unit price (net of discount), amount and optional unit of measure.</summary>
public sealed record FiscalDocumentLine(decimal Quantity, string Description, decimal UnitPrice, decimal Amount, string? Unit = null);

/// <summary>Totals of a fiscal document. Letter A discriminates VAT, letter B prints the contained VAT (Ley 27.743).</summary>
public sealed record FiscalDocumentTotals(
    decimal Subtotal,
    decimal VatPercent,
    decimal VatAmount,
    decimal IncludedVat,
    decimal IibbPercent,
    decimal IibbAmount,
    decimal Total)
{
    /// <summary>
    /// Totals of an invoice. Migrated invoices A keep the VAT in <c>IncludedVAT</c> with <c>VATAmount = 0</c> (legacy "totalIva"),
    /// so letter A prints <paramref name="vatAmount"/> when positive and the included VAT otherwise; letter B is unchanged.
    /// </summary>
    public static FiscalDocumentTotals ForInvoice(
        string letter, decimal subtotal, decimal vatPercent, decimal vatAmount, decimal includedVat,
        decimal iibbPercent, decimal iibbAmount, decimal total)
    {
        var isLetterA = string.Equals(letter?.Trim(), "A", StringComparison.OrdinalIgnoreCase);
        var printedVat = isLetterA && vatAmount <= 0m ? includedVat : vatAmount;
        return new FiscalDocumentTotals(subtotal, vatPercent, printedVat, includedVat, iibbPercent, iibbAmount, total);
    }
}

/// <summary>
/// Everything a fiscal document (invoice today; credit and debit notes next) needs to be laid out.
/// <see cref="AfipCode"/> is the AFIP voucher type (invoice A=01/B=06, debit note 02/07, credit note 03/08).
/// </summary>
public sealed record FiscalDocumentData
{
    public required string Title { get; init; }
    public required string Letter { get; init; }
    public required int AfipCode { get; init; }
    public required int PointOfSale { get; init; }
    public required long Number { get; init; }
    /// <summary>Customer code printed by the quote template (legacy "CodigoCliente").</summary>
    public string? CustomerCode { get; init; }
    public required DateTime Date { get; init; }
    public required FiscalDocumentCustomer Customer { get; init; }
    public string? SaleCondition { get; init; }
    /// <summary>Related document printed in the conditions bar: the delivery note for invoices/debit notes, the credited invoice for credit notes.</summary>
    public string? DeliveryNoteReference { get; init; }
    public string ReferenceLabel { get; init; } = "Remito:";

    /// <summary>False for the quote (legacy FormPresupuesto): no letter box, fiscal data, VAT breakdown, CAE or QR.</summary>
    public bool IsFiscal { get; init; } = true;
    public string? Clarification { get; init; }
    public IReadOnlyList<FiscalDocumentLine> Lines { get; init; } = [];
    public required FiscalDocumentTotals Totals { get; init; }
    public string? Cae { get; init; }
    public DateTime? CaeExpirationDate { get; init; }

    public bool ItemizesVat => string.Equals(Letter, "A", StringComparison.OrdinalIgnoreCase);

    public string FormattedNumber => IsFiscal
        ? string.Create(CultureInfo.InvariantCulture, $"{PointOfSale:0000}-{Number:00000000}")
        : string.Create(CultureInfo.InvariantCulture, $"{Number:00000000}");
}
