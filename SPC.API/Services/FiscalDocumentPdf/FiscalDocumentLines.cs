namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>Maps stored document details to printed lines (unit price net of the line discount, as in the invoice).</summary>
public static class FiscalDocumentLines
{
    public static IReadOnlyList<FiscalDocumentLine> From(
        IEnumerable<(decimal Quantity, string? Description, decimal UnitPrice, decimal DiscountPercent, decimal Subtotal, string? Unit)> details) =>
        details.Select(detail => new FiscalDocumentLine(
            detail.Quantity,
            detail.Description ?? "",
            detail.UnitPrice - detail.UnitPrice * detail.DiscountPercent / 100m,
            detail.Subtotal,
            detail.Unit)).ToList();
}
