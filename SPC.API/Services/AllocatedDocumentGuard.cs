using Microsoft.EntityFrameworkCore;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Shared.Errors;

namespace SPC.API.Services;

/// <summary>
/// Blocks voiding a receivable document while it has active (non-reversed) payment allocations.
/// </summary>
public static class AllocatedDocumentGuard
{
    public static async Task EnsureNoActiveAllocationsAsync(SPCDbContext db, AllocatableDocumentKind kind, int documentId)
    {
        var allocations = db.PaymentAllocations.Where(allocation => !allocation.IsReversed && allocation.DocumentKind == kind);
        var hasActiveAllocations = kind switch
        {
            AllocatableDocumentKind.Invoice => await allocations.AnyAsync(allocation => allocation.InvoiceId == documentId),
            AllocatableDocumentKind.DebitNote => await allocations.AnyAsync(allocation => allocation.DebitNoteId == documentId),
            AllocatableDocumentKind.Quote => await allocations.AnyAsync(allocation => allocation.QuoteId == documentId),
            AllocatableDocumentKind.InternalDebitNote => await allocations.AnyAsync(allocation => allocation.InternalDebitNoteId == documentId),
            _ => false
        };

        if (hasActiveAllocations)
            throw new DocumentHasActiveAllocationsException();
    }
}

public sealed class DocumentHasActiveAllocationsException : BusinessRuleException
{
    public DocumentHasActiveAllocationsException()
        : base(
            BusinessErrorCodes.DocumentHasActiveAllocations,
            "No se puede anular: el comprobante tiene pagos imputados. Desimpute los pagos primero.")
    {
    }
}
