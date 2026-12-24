using Microsoft.Extensions.Options;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Errors;

namespace SPC.API.Services;

/// <summary>Invoice A/B PDF on the shared fiscal document layout (legacy FormImpriir.frm).</summary>
public sealed class InvoicePdfService : IInvoicePdfService
{
    private readonly CompanyPrintOptions _company;
    private readonly FiscalDocumentPdfRenderer _renderer;

    public InvoicePdfService(IOptions<CompanyPrintOptions> company)
    {
        _company = company.Value;
        _renderer = new FiscalDocumentPdfRenderer(_company.LogoPath);
    }

    public byte[] Create(FiscalDocumentData invoice)
    {
        if (string.IsNullOrWhiteSpace(invoice.Cae))
            throw new InvoicePrintRequiresCaeException();
        var pages = FiscalDocumentLayout.Build(invoice, _company);
        return _renderer.Render($"Factura {invoice.Letter} {invoice.FormattedNumber}", pages);
    }
}

/// <summary>Fiscal invoices without CAE cannot be printed (S7, legacy FormImpriir.frm:383).</summary>
public sealed class InvoicePrintRequiresCaeException()
    : BusinessRuleException(BusinessErrorCodes.InvoicePrintRequiresCae, "No se puede imprimir la factura: no tiene CAE.");
