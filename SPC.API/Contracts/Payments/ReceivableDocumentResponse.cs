namespace SPC.API.Contracts.Payments;

/// <summary>
/// Settlement view of a receivable document (Invoice, Debit Note, Quote or Internal Debit Note).
/// Outstanding = Total - active linked credit notes - active allocations.
/// </summary>
public class ReceivableDocumentResponse
{
    public string DocumentKind { get; set; } = "";
    public int DocumentId { get; set; }
    public int BranchId { get; set; }
    public int CustomerId { get; set; }
    public string Description { get; set; } = "";

    /// <summary>Stable document type code (invoice, debit_note, quote, internal_debit_note) for clients that name it themselves.</summary>
    public string DocumentTypeCode { get; set; } = "";

    /// <summary>Voucher letter (A/B) when the document has one.</summary>
    public string? DocumentLetter { get; set; }

    /// <summary>Point of sale, only for fiscal vouchers.</summary>
    public int? PointOfSale { get; set; }

    /// <summary>Document number.</summary>
    public long Number { get; set; }

    public DateTime Date { get; set; }
    public decimal Total { get; set; }
    public decimal LinkedCreditNotes { get; set; }
    public decimal Allocated { get; set; }
    public decimal Outstanding { get; set; }
    public string Status { get; set; } = "";
    public bool IsVoided { get; set; }
}
