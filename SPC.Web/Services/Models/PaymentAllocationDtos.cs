namespace SPC.Web.Services.Models;

/// <summary>
/// Settlement view of a receivable document (Invoice, DebitNote, Quote or InternalDebitNote).
/// </summary>
public class ReceivableDocumentDto
{
    public string DocumentKind { get; set; } = "";
    public int DocumentId { get; set; }
    public int BranchId { get; set; }
    public int CustomerId { get; set; }
    public string Description { get; set; } = "";

    /// <summary>Stable document type code (invoice, debit_note, quote, internal_debit_note); null when the API does not send it.</summary>
    public string? DocumentTypeCode { get; set; }
    public string? DocumentLetter { get; set; }
    public int? PointOfSale { get; set; }
    public long Number { get; set; }

    public DateTime Date { get; set; }
    public decimal Total { get; set; }
    public decimal LinkedCreditNotes { get; set; }
    public decimal Allocated { get; set; }
    public decimal Outstanding { get; set; }
    public string Status { get; set; } = "";
    public bool IsVoided { get; set; }
}

/// <summary>
/// One allocation of a payment to a receivable document.
/// </summary>
public class PaymentAllocationDto
{
    public int Id { get; set; }
    public string DocumentKind { get; set; } = "";
    public int DocumentId { get; set; }
    public string DocumentDescription { get; set; } = "";

    /// <summary>Stable document type code (invoice, debit_note, quote, internal_debit_note); null when the API does not send it.</summary>
    public string? DocumentTypeCode { get; set; }
    public string? DocumentLetter { get; set; }
    public int? PointOfSale { get; set; }
    public long Number { get; set; }

    public decimal Amount { get; set; }
    public DateTime AllocatedAt { get; set; }
    public bool IsReversed { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }
}

public class CreatePaymentAllocationDto
{
    public string DocumentKind { get; set; } = "";
    public int DocumentId { get; set; }
    public decimal Amount { get; set; }
}
