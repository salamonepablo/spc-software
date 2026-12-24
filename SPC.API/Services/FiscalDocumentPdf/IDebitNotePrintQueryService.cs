namespace SPC.API.Services.FiscalDocumentPdf;

public interface IDebitNotePrintQueryService
{
    Task<FiscalDocumentData?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
