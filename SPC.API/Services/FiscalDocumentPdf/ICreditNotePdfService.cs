namespace SPC.API.Services.FiscalDocumentPdf;

public interface ICreditNotePdfService
{
    /// <summary>Renders the credit note (ORIGINAL then DUPLICADO). Throws <see cref="CreditNotePrintRequiresCaeException"/> without CAE.</summary>
    byte[] Create(FiscalDocumentData document);
}
