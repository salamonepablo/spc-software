using Microsoft.Extensions.Options;
using SPC.API.Services.FiscalDocumentPdf;

namespace SPC.API.Services;

/// <summary>Quote PDF on the shared layout without letter box, VAT, CAE or QR (legacy FormPresupuesto.frm); always printable.</summary>
public sealed class QuotePdfService : IQuotePdfService
{
    private readonly CompanyPrintOptions _company;
    private readonly FiscalDocumentPdfRenderer _renderer;

    public QuotePdfService(IOptions<CompanyPrintOptions> company)
    {
        _company = company.Value;
        _renderer = new FiscalDocumentPdfRenderer(_company.LogoPath);
    }

    public byte[] Create(FiscalDocumentData document)
    {
        var pages = FiscalDocumentLayout.Build(document, _company);
        return _renderer.Render($"Presupuesto {document.FormattedNumber}", pages);
    }
}
