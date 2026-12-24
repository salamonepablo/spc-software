namespace SPC.API.Services.FiscalDocumentPdf;

public interface IQuotePdfService
{
    /// <summary>Renders the quote (ORIGINAL then DUPLICADO). Quotes are always printable.</summary>
    byte[] Create(FiscalDocumentData document);
}
