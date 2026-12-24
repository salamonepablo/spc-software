namespace SPC.API.Services.FiscalDocumentPdf;

public interface IInvoicePrintQueryService
{
    Task<FiscalDocumentData?> GetByIdAsync(int invoiceId, CancellationToken cancellationToken = default);
}
