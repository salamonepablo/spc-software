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
    public DateTime Date { get; set; }
    public decimal Total { get; set; }
    public decimal LinkedCreditNotes { get; set; }
    public decimal Allocated { get; set; }
    public decimal Outstanding { get; set; }
    public string Status { get; set; } = "";
    public bool IsVoided { get; set; }
}
