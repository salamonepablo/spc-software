using Microsoft.Extensions.Options;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Errors;

namespace SPC.API.Services;

/// <summary>Credit note A/B PDF on the shared fiscal document layout (legacy FormImprimirNC.frm).</summary>
public sealed class CreditNotePdfService : ICreditNotePdfService
{
    private readonly CompanyPrintOptions _company;
    private readonly FiscalDocumentPdfRenderer _renderer;

    public CreditNotePdfService(IOptions<CompanyPrintOptions> company)
    {
        _company = company.Value;
        _renderer = new FiscalDocumentPdfRenderer(_company.LogoPath);
    }

    public byte[] Create(FiscalDocumentData document)
    {
        if (string.IsNullOrWhiteSpace(document.Cae))
            throw new CreditNotePrintRequiresCaeException();
        var pages = FiscalDocumentLayout.Build(document, _company);
        return _renderer.Render($"Nota de crédito {document.Letter} {document.FormattedNumber}", pages);
    }
}

/// <summary>Fiscal credit notes without CAE cannot be printed (S7, legacy FormImprimirNC.frm).</summary>
public sealed class CreditNotePrintRequiresCaeException()
    : BusinessRuleException(BusinessErrorCodes.CreditNotePrintRequiresCae, "No se puede imprimir la nota de crédito: no tiene CAE.");
