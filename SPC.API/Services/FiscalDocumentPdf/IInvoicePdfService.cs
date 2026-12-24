namespace SPC.API.Services.FiscalDocumentPdf;

public interface IInvoicePdfService
{
    /// <summary>Renders the invoice (ORIGINAL then DUPLICADO). Throws <see cref="InvoicePrintRequiresCaeException"/> without CAE.</summary>
    byte[] Create(FiscalDocumentData invoice);
}
