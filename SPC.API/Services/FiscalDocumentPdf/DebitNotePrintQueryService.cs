using Microsoft.EntityFrameworkCore;
using SPC.API.Data;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>Loads a debit note and maps it to the printable <see cref="FiscalDocumentData"/>.</summary>
public sealed class DebitNotePrintQueryService : IDebitNotePrintQueryService
{
    private readonly SPCDbContext _db;

    public DebitNotePrintQueryService(SPCDbContext db) => _db = db;

    public async Task<FiscalDocumentData?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var note = await _db.DebitNotes.AsNoTracking()
            .Include(item => item.Customer).ThenInclude(customer => customer!.TaxCondition)
            .Include(item => item.Details).ThenInclude(detail => detail.Product)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (note == null)
            return null;

        var deliveryNote = note.DeliveryNoteId == null
            ? null
            : await _db.DeliveryNotes.AsNoTracking().FirstOrDefaultAsync(item => item.Id == note.DeliveryNoteId, cancellationToken);

        var customer = note.Customer;
        var isLetterA = (int)note.VoucherType == AfipVoucherType.ForDebitNote("A");
        return new FiscalDocumentData
        {
            Title = "NOTA DE DEBITO",
            Letter = isLetterA ? "A" : "B",
            AfipCode = (int)note.VoucherType,
            PointOfSale = note.PointOfSale,
            Number = note.DebitNoteNumber,
            Date = note.DebitNoteDate,
            Customer = FiscalDocumentCustomer.FromStored(
                customer?.CompanyName ?? "", customer?.CUIT, customer?.Address, customer?.City, customer?.Phone,
                customer?.TaxCondition?.Description, customer?.TaxCondition?.Code),
            SaleCondition = note.SalesCondition,
            DeliveryNoteReference = deliveryNote == null ? null : $"{deliveryNote.PointOfSale:0000}-{deliveryNote.DeliveryNoteNumber:00000000}",
            Clarification = note.Notes,
            Lines = FiscalDocumentLines.From(note.Details.OrderBy(detail => detail.ItemNumber)
                .Select(detail => (detail.Quantity, detail.Product?.Description, detail.UnitPrice, detail.DiscountPercent, detail.Subtotal, detail.UnitOfMeasure))),
            // DebitNote has no IVA-contenido field: letter B prints the stored VATAmount (nothing is computed here).
            Totals = new FiscalDocumentTotals(note.Subtotal, note.VATPercent, note.VATAmount, note.VATAmount, note.IIBBPercent, note.IIBBAmount, note.Total),
            Cae = note.CAE,
            CaeExpirationDate = note.CAEExpirationDate
        };
    }
}
