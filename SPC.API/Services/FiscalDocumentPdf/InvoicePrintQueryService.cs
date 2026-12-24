using Microsoft.EntityFrameworkCore;
using SPC.API.Data;
using SPC.Shared.Models;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>Loads an invoice and maps it to the printable <see cref="FiscalDocumentData"/>.</summary>
public sealed class InvoicePrintQueryService : IInvoicePrintQueryService
{
    private readonly SPCDbContext _db;

    public InvoicePrintQueryService(SPCDbContext db) => _db = db;

    public async Task<FiscalDocumentData?> GetByIdAsync(int invoiceId, CancellationToken cancellationToken = default)
    {
        var invoice = await _db.Invoices.AsNoTracking()
            .Include(item => item.Customer).ThenInclude(customer => customer.TaxCondition)
            .Include(item => item.Details).ThenInclude(detail => detail.Product)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Id == invoiceId, cancellationToken);
        if (invoice == null)
            return null;

        var deliveryNote = await _db.DeliveryNotes.AsNoTracking()
            .Where(note => note.Id == invoice.DeliveryNoteId || note.InvoiceId == invoice.Id)
            .OrderBy(note => note.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var customer = invoice.Customer;
        return new FiscalDocumentData
        {
            Title = "FACTURA",
            Letter = invoice.InvoiceType,
            AfipCode = AfipVoucherType.ForInvoice(invoice.InvoiceType),
            PointOfSale = invoice.PointOfSale,
            Number = invoice.InvoiceNumber,
            Date = invoice.InvoiceDate,
            Customer = FiscalDocumentCustomer.FromStored(
                customer.CompanyName, customer.CUIT, customer.Address, customer.City, customer.Phone,
                customer.TaxCondition?.Description, customer.TaxCondition?.Code),
            SaleCondition = invoice.SalesCondition,
            DeliveryNoteReference = deliveryNote == null ? null : $"{deliveryNote.PointOfSale:0000}-{deliveryNote.DeliveryNoteNumber:00000000}",
            Clarification = invoice.Clarification,
            Lines = invoice.Details.OrderBy(detail => detail.ItemNumber).Select(detail => new FiscalDocumentLine(
                detail.Quantity,
                detail.Product?.Description ?? "",
                detail.UnitPrice - detail.UnitPrice * detail.DiscountPercent / 100m,
                detail.Subtotal)).ToList(),
            Totals = FiscalDocumentTotals.ForInvoice(
                invoice.InvoiceType, invoice.Subtotal, invoice.VATPercent, invoice.VATAmount, invoice.IncludedVAT,
                invoice.IIBBPercent, invoice.IIBBPerceptionAmount, invoice.Total),
            Cae = invoice.CAE,
            CaeExpirationDate = invoice.CAEExpirationDate
        };
    }
}

/// <summary>AFIP voucher type codes shared by every fiscal document (invoice A=01/B=06, debit note 02/07, credit note 03/08).</summary>
public static class AfipVoucherType
{
    public static int ForInvoice(string letter) => Pick(letter, 1, 6);
    public static int ForDebitNote(string letter) => Pick(letter, 2, 7);
    public static int ForCreditNote(string letter) => Pick(letter, 3, 8);

    private static int Pick(string letter, int a, int b) => string.Equals(letter?.Trim(), "A", StringComparison.OrdinalIgnoreCase) ? a : b;
}
