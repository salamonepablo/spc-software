using SPC.API.Contracts.Payments;
using SPC.Shared.Models;

namespace SPC.API.Services;

public interface IReceivableDocumentQueryService
{
    /// <summary>
    /// Open (Pending/Partial) non-voided documents of a customer for a line, ordered by date then id.
    /// Historical documents without allocations (Unknown) are included only when requested.
    /// </summary>
    Task<IReadOnlyList<ReceivableDocumentResponse>> GetAllocatableDocumentsAsync(int customerId, AccountLineType line, bool includeHistorical);

    Task<ReceivableDocumentResponse?> GetAsync(AllocatableDocumentKind kind, int documentId);
}
