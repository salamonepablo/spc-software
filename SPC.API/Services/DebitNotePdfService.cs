using Microsoft.Extensions.Options;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Errors;

namespace SPC.API.Services;

/// <summary>Debit note A/B PDF on the shared fiscal document layout (legacy FormImprimirND.frm).</summary>
public sealed class DebitNotePdfService : IDebitNotePdfService
{
    private readonly CompanyPrintOptions _company;
    private readonly FiscalDocumentPdfRenderer _renderer;

    public DebitNotePdfService(IOptions<CompanyPrintOptions> company)
    {
        _company = company.Value;
        _renderer = new FiscalDocumentPdfRenderer(_company.LogoPath);
    }

    public byte[] Create(FiscalDocumentData document)
    {
        if (string.IsNullOrWhiteSpace(document.Cae))
            throw new DebitNotePrintRequiresCaeException();
        var pages = FiscalDocumentLayout.Build(document, _company);
        return _renderer.Render($"Nota de débito {document.Letter} {document.FormattedNumber}", pages);
    }
}

/// <summary>Fiscal debit notes without CAE cannot be printed (S7, legacy FormImprimirND.frm).</summary>
public sealed class DebitNotePrintRequiresCaeException()
    : BusinessRuleException(BusinessErrorCodes.DebitNotePrintRequiresCae, "No se puede imprimir la nota de débito: no tiene CAE.");
