using System.ComponentModel.DataAnnotations;

namespace SPC.Shared.Models;

/// <summary>
/// Receivable document kinds a payment can be allocated to.
/// Billing (L1): Invoice, DebitNote. Budget (L2): Quote, InternalDebitNote.
/// </summary>
public enum AllocatableDocumentKind
{
    Invoice = 1,
    DebitNote = 2,
    Quote = 3,
    InternalDebitNote = 4
}

/// <summary>
/// Settlement status of a receivable document.
/// Unknown applies to historical documents without any active allocation.
/// </summary>
public enum DocumentSettlementStatus
{
    Unknown = 0,
    Pending = 1,
    Partial = 2,
    Paid = 3
}

/// <summary>
/// Allocation (imputacion) of part of a payment to one receivable document.
/// Allocations never post current-account movements and are reversed, never deleted.
/// Exactly one document foreign key matching <see cref="DocumentKind"/> is set.
/// </summary>
public class PaymentAllocation
{
    public int Id { get; set; }

    public int PaymentId { get; set; }
    public Payment? Payment { get; set; }

    public AllocatableDocumentKind DocumentKind { get; set; }

    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public int? DebitNoteId { get; set; }
    public DebitNote? DebitNote { get; set; }

    public int? QuoteId { get; set; }
    public Quote? Quote { get; set; }

    public int? InternalDebitNoteId { get; set; }
    public InternalDebitNote? InternalDebitNote { get; set; }

    public decimal Amount { get; set; }

    public DateTime AllocatedAt { get; set; }

    public bool IsReversed { get; set; }

    public DateTime? ReversedAt { get; set; }

    [StringLength(200)]
    public string? ReversalReason { get; set; }

    // Audit (S6): AllocatedAt/ReversedAt keep their business meaning; these record who acted and when (UTC).
    // Null on rows created before auditing existed.
    public string? AllocatedByUserId { get; set; }
    public string? AllocatedByUserName { get; set; }
    public DateTime? AllocatedAtUtc { get; set; }
    public string? ReversedByUserId { get; set; }
    public string? ReversedByUserName { get; set; }
    public DateTime? ReversedAtUtc { get; set; }

    public int DocumentId => DocumentKind switch
    {
        AllocatableDocumentKind.Invoice => InvoiceId ?? 0,
        AllocatableDocumentKind.DebitNote => DebitNoteId ?? 0,
        AllocatableDocumentKind.Quote => QuoteId ?? 0,
        AllocatableDocumentKind.InternalDebitNote => InternalDebitNoteId ?? 0,
        _ => 0
    };
}
