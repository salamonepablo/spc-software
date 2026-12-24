using Microsoft.EntityFrameworkCore;
using SPC.API.Data;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>Loads a credit note and maps it to the printable <see cref="FiscalDocumentData"/>.</summary>
public sealed class CreditNotePrintQueryService : ICreditNotePrintQueryService
{
    private readonly SPCDbContext _db;

    public CreditNotePrintQueryService(SPCDbContext db) => _db = db;

    public async Task<FiscalDocumentData?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var note = await _db.CreditNotes.AsNoTracking()
            .Include(item => item.Customer).ThenInclude(customer => customer!.TaxCondition)
            .Include(item => item.Invoice)
            .Include(item => item.Details).ThenInclude(detail => detail.Product)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (note == null)
            return null;

        var customer = note.Customer;
        var invoice = note.Invoice;
        var isLetterA = (int)note.VoucherType == AfipVoucherType.ForCreditNote("A");
        return new FiscalDocumentData
        {
            Title = "NOTA DE CREDITO",
            Letter = isLetterA ? "A" : "B",
            AfipCode = (int)note.VoucherType,
            PointOfSale = note.PointOfSale,
            Number = note.CreditNoteNumber,
            Date = note.CreditNoteDate,
            Customer = FiscalDocumentCustomer.FromStored(
                customer?.CompanyName ?? "", customer?.CUIT, customer?.Address, customer?.City, customer?.Phone,
                customer?.TaxCondition?.Description, customer?.TaxCondition?.Code),
            SaleCondition = note.SalesCondition,
            ReferenceLabel = "Factura:",
            DeliveryNoteReference = invoice == null ? null : $"{invoice.InvoiceType} {invoice.PointOfSale:0000}-{invoice.InvoiceNumber:00000000}",
            Clarification = note.Notes,
            Lines = FiscalDocumentLines.From(note.Details.OrderBy(detail => detail.ItemNumber)
                .Select(detail => (detail.Quantity, detail.Product?.Description, detail.UnitPrice, detail.DiscountPercent, detail.Subtotal, detail.UnitOfMeasure))),
            // CreditNote has no IVA-contenido field: letter B prints the stored VATAmount (nothing is computed here).
            Totals = new FiscalDocumentTotals(note.Subtotal, note.VATPercent, note.VATAmount, note.VATAmount, note.IIBBPercent, note.IIBBAmount, note.Total),
            Cae = note.CAE,
            CaeExpirationDate = note.CAEExpirationDate
        };
    }
}
