namespace SPC.API.Services.FiscalDocumentPdf;

public interface IDebitNotePdfService
{
    /// <summary>Renders the debit note (ORIGINAL then DUPLICADO). Throws <see cref="DebitNotePrintRequiresCaeException"/> without CAE.</summary>
    byte[] Create(FiscalDocumentData document);
}
