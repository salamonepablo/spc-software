namespace SPC.API.Services.FiscalDocumentPdf;

public interface ICreditNotePrintQueryService
{
    Task<FiscalDocumentData?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
