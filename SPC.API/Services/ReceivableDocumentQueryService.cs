using Microsoft.EntityFrameworkCore;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Shared.Settlement;

namespace SPC.API.Services;

public class ReceivableDocumentQueryService : IReceivableDocumentQueryService
{
    private readonly SPCDbContext _db;

    public ReceivableDocumentQueryService(SPCDbContext db) => _db = db;

    public async Task<IReadOnlyList<ReceivableDocumentResponse>> GetAllocatableDocumentsAsync(int customerId, AccountLineType line, bool includeHistorical)
    {
        var kinds = Enum.GetValues<AllocatableDocumentKind>().Where(kind => DocumentSettlement.CanAllocate(line, kind));
        var documents = new List<ReceivableDocumentResponse>();
        foreach (var kind in kinds)
            documents.AddRange(await LoadAsync(kind, customerId, documentId: null));

        return documents
            .Where(document => document.Status is nameof(DocumentSettlementStatus.Pending) or nameof(DocumentSettlementStatus.Partial)
                || (includeHistorical && document.Status == nameof(DocumentSettlementStatus.Unknown)))
            .OrderBy(document => document.Date)
            .ThenBy(document => document.DocumentId)
            .ThenBy(document => document.DocumentKind, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<ReceivableDocumentResponse?> GetAsync(AllocatableDocumentKind kind, int documentId) =>
        (await LoadAsync(kind, customerId: null, documentId)).SingleOrDefault();

    private async Task<List<ReceivableDocumentResponse>> LoadAsync(AllocatableDocumentKind kind, int? customerId, int? documentId)
    {
        var rows = await LoadRowsAsync(kind, customerId, documentId);
        if (rows.Count == 0)
            return new List<ReceivableDocumentResponse>();

        var ids = rows.Select(row => row.Id).ToList();
        var allocated = await SumActiveAllocationsAsync(kind, ids);
        var linkedCreditNotes = kind == AllocatableDocumentKind.Invoice
            ? await SumActiveLinkedCreditNotesAsync(ids)
            : new Dictionary<int, decimal>();

        return rows.Select(row =>
        {
            var creditNotes = linkedCreditNotes.GetValueOrDefault(row.Id);
            var settlement = DocumentSettlement.Calculate(row.Total, creditNotes, allocated.GetValueOrDefault(row.Id), row.IsHistorical);
            return new ReceivableDocumentResponse
            {
                DocumentKind = kind.ToString(),
                DocumentId = row.Id,
                BranchId = row.BranchId,
                CustomerId = row.CustomerId,
                Description = row.Description,
                DocumentTypeCode = row.Parts.TypeCode,
                DocumentLetter = row.Parts.Letter,
                PointOfSale = row.Parts.PointOfSale,
                Number = row.Parts.Number,
                Date = row.Date,
                Total = row.Total,
                LinkedCreditNotes = creditNotes,
                Allocated = settlement.Allocated,
                Outstanding = settlement.Outstanding,
                Status = settlement.Status.ToString(),
                IsVoided = row.IsVoided
            };
        }).ToList();
    }

    /// <summary>Customer filter lists only non-voided documents; id filter returns the document regardless of state.</summary>
    private async Task<List<DocumentRow>> LoadRowsAsync(AllocatableDocumentKind kind, int? customerId, int? documentId)
    {
        switch (kind)
        {
            case AllocatableDocumentKind.Invoice:
            {
                var query = _db.Invoices.AsNoTracking();
                if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId.Value && !item.IsVoided);
                if (documentId.HasValue) query = query.Where(item => item.Id == documentId.Value);
                var items = await query.Select(item => new { item.Id, item.BranchId, item.CustomerId, item.InvoiceType, item.PointOfSale, item.InvoiceNumber, item.InvoiceDate, item.Total, item.IsVoided, item.IsHistoricalSettlement }).ToListAsync();
                return items.Select(item => new DocumentRow(item.Id, item.BranchId, item.CustomerId,
                    ReceivableDocumentFormat.Invoice(item.InvoiceType, item.PointOfSale, item.InvoiceNumber),
                    ReceivableDocumentParts.Invoice(item.InvoiceType, item.PointOfSale, item.InvoiceNumber),
                    item.InvoiceDate, item.Total, item.IsVoided, item.IsHistoricalSettlement)).ToList();
            }
            case AllocatableDocumentKind.DebitNote:
            {
                var query = _db.DebitNotes.AsNoTracking();
                if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId.Value && !item.IsVoided);
                if (documentId.HasValue) query = query.Where(item => item.Id == documentId.Value);
                var items = await query.Select(item => new { item.Id, item.BranchId, item.CustomerId, item.VoucherType, item.PointOfSale, item.DebitNoteNumber, item.DebitNoteDate, item.Total, item.IsVoided, item.IsHistoricalSettlement }).ToListAsync();
                return items.Select(item => new DocumentRow(item.Id, item.BranchId, item.CustomerId,
                    ReceivableDocumentFormat.DebitNote(item.VoucherType, item.PointOfSale, item.DebitNoteNumber),
                    ReceivableDocumentParts.DebitNote(item.VoucherType, item.PointOfSale, item.DebitNoteNumber),
                    item.DebitNoteDate, item.Total, item.IsVoided, item.IsHistoricalSettlement)).ToList();
            }
            case AllocatableDocumentKind.Quote:
            {
                var query = _db.Quotes.AsNoTracking();
                if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId.Value && !item.IsVoided);
                if (documentId.HasValue) query = query.Where(item => item.Id == documentId.Value);
                var items = await query.Select(item => new { item.Id, item.BranchId, item.CustomerId, item.QuoteNumber, item.QuoteDate, item.Total, item.IsVoided, item.IsHistoricalSettlement }).ToListAsync();
                return items.Select(item => new DocumentRow(item.Id, item.BranchId, item.CustomerId,
                    ReceivableDocumentFormat.Quote(item.QuoteNumber),
                    ReceivableDocumentParts.Quote(item.QuoteNumber),
                    item.QuoteDate, item.Total, item.IsVoided, item.IsHistoricalSettlement)).ToList();
            }
            case AllocatableDocumentKind.InternalDebitNote:
            {
                var query = _db.InternalDebitNotes.AsNoTracking();
                if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId.Value && !item.IsVoided);
                if (documentId.HasValue) query = query.Where(item => item.Id == documentId.Value);
                var items = await query.Select(item => new { item.Id, item.BranchId, item.CustomerId, item.VoucherType, item.InternalDebitNumber, item.DebitDate, item.Total, item.IsVoided, item.IsHistoricalSettlement }).ToListAsync();
                return items.Select(item => new DocumentRow(item.Id, item.BranchId, item.CustomerId,
                    ReceivableDocumentFormat.InternalDebitNote(item.VoucherType, item.InternalDebitNumber),
                    ReceivableDocumentParts.InternalDebitNote(item.VoucherType, item.InternalDebitNumber),
                    item.DebitDate, item.Total, item.IsVoided, item.IsHistoricalSettlement)).ToList();
            }
            default:
                return new List<DocumentRow>();
        }
    }

    private async Task<Dictionary<int, decimal>> SumActiveAllocationsAsync(AllocatableDocumentKind kind, List<int> ids)
    {
        var active = _db.PaymentAllocations.AsNoTracking().Where(allocation => !allocation.IsReversed && allocation.DocumentKind == kind);
        var amounts = kind switch
        {
            AllocatableDocumentKind.Invoice => active.Where(a => a.InvoiceId != null && ids.Contains(a.InvoiceId.Value)).Select(a => new DocumentAmount(a.InvoiceId!.Value, a.Amount)),
            AllocatableDocumentKind.DebitNote => active.Where(a => a.DebitNoteId != null && ids.Contains(a.DebitNoteId.Value)).Select(a => new DocumentAmount(a.DebitNoteId!.Value, a.Amount)),
            AllocatableDocumentKind.Quote => active.Where(a => a.QuoteId != null && ids.Contains(a.QuoteId.Value)).Select(a => new DocumentAmount(a.QuoteId!.Value, a.Amount)),
            _ => active.Where(a => a.InternalDebitNoteId != null && ids.Contains(a.InternalDebitNoteId.Value)).Select(a => new DocumentAmount(a.InternalDebitNoteId!.Value, a.Amount))
        };

        return Sum(await amounts.ToListAsync());
    }

    private async Task<Dictionary<int, decimal>> SumActiveLinkedCreditNotesAsync(List<int> invoiceIds)
    {
        var amounts = await _db.CreditNotes.AsNoTracking()
            .Where(note => !note.IsVoided && note.InvoiceId != null && invoiceIds.Contains(note.InvoiceId.Value))
            .Select(note => new DocumentAmount(note.InvoiceId!.Value, note.Total))
            .ToListAsync();
        return Sum(amounts);
    }

    private static Dictionary<int, decimal> Sum(IEnumerable<DocumentAmount> amounts) => amounts
        .GroupBy(amount => amount.DocumentId)
        .ToDictionary(group => group.Key, group => group.Sum(amount => amount.Amount));

    private sealed record DocumentAmount(int DocumentId, decimal Amount);

    private sealed record DocumentRow(int Id, int BranchId, int CustomerId, string Description, ReceivableDocumentParts Parts, DateTime Date, decimal Total, bool IsVoided, bool IsHistorical);
}
