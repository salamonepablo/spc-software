using Microsoft.EntityFrameworkCore;
using SPC.API.Data;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>Loads a quote and maps it to the printable (non-fiscal) <see cref="FiscalDocumentData"/>.</summary>
public sealed class QuotePrintQueryService : IQuotePrintQueryService
{
    private readonly SPCDbContext _db;

    public QuotePrintQueryService(SPCDbContext db) => _db = db;

    public async Task<FiscalDocumentData?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var quote = await _db.Quotes.AsNoTracking()
            .Include(item => item.Customer).ThenInclude(customer => customer!.TaxCondition)
            .Include(item => item.Details).ThenInclude(detail => detail.Product)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (quote == null)
            return null;

        var customer = quote.Customer;
        return new FiscalDocumentData
        {
            Title = "PRESUPUESTO",
            IsFiscal = false,
            Letter = "X",
            AfipCode = 0,
            PointOfSale = 0,
            Number = quote.QuoteNumber,
            CustomerCode = quote.CustomerId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Date = quote.QuoteDate,
            Customer = FiscalDocumentCustomer.FromStored(
                customer?.CompanyName ?? "", customer?.CUIT, customer?.Address, customer?.City, customer?.Phone,
                customer?.TaxCondition?.Description, customer?.TaxCondition?.Code),
            Clarification = quote.Notes,
            Lines = FiscalDocumentLines.From(quote.Details.OrderBy(detail => detail.ItemNumber)
                .Select(detail => (detail.Quantity, detail.Product?.Description, detail.UnitPrice, detail.DiscountPercent, detail.Subtotal, detail.UnitOfMeasure))),
            Totals = new FiscalDocumentTotals(quote.Subtotal, 0m, 0m, 0m, 0m, 0m, quote.Total)
        };
    }
}
