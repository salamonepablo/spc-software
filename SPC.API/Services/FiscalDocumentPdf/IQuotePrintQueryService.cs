namespace SPC.API.Services.FiscalDocumentPdf;

public interface IQuotePrintQueryService
{
    Task<FiscalDocumentData?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
