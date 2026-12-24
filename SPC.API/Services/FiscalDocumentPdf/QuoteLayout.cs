namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>
/// Pure layout of the quote as drawn by the legacy FormPresupuesto.frm (Imprimir / DibujarFormulario): a framed template with
/// letter X, no company block or customer CUIT, dotted 8 mm rows, "PRECIO Unit." and "TOTAL $". Coordinates are legacy millimetres.
/// </summary>
internal static class QuoteLayout
{
    private const double FirstRowY = 82;
    private const double RowPitch = 8;
    private const int DescriptionWidth = 36;

    public static IReadOnlyList<FiscalDocumentPage> Build(FiscalDocumentData data, IReadOnlyList<string> copies)
    {
        var rows = FiscalDocumentLayout.BuildRows(data.Lines, DescriptionWidth);
        var chunks = rows.Count == 0 ? [new List<FiscalDocumentLayout.Row>()] : rows.Chunk(FiscalDocumentLayout.RowsPerPage).Select(chunk => chunk.ToList()).ToList();
        var pages = new List<FiscalDocumentPage>();
        foreach (var copy in copies)
        {
            for (var index = 0; index < chunks.Count; index++)
            {
                var elements = new List<LayoutElement>();
                DrawTemplate(elements, copy);
                DrawHeaderData(elements, data);
                DrawRows(elements, chunks[index]);
                if (index == chunks.Count - 1)
                {
                    elements.Add(new TextElement(FiscalDocumentLayout.Money(data.Totals.Total), 197, 263, 11, Bold: true, Alignment: TextAlignment.Right));
                }
                else
                {
                    elements.Add(new TextElement("Continúa en la página siguiente", 60, 264, 9, Bold: true));
                }
                pages.Add(new FiscalDocumentPage(copy, index + 1, chunks.Count, elements));
            }
        }
        return pages;
    }

    private static void DrawTemplate(List<LayoutElement> elements, string copy)
    {
        elements.Add(new RectangleElement(25, 10, 175, 265));
        elements.Add(new LineElement(25, 72, 200, 72));
        elements.Add(new RectangleElement(108, 12, 90, 23));
        elements.Add(new TextElement("Documento no válido como Factura", 120, 15, 9));
        elements.Add(new RectangleElement(112, 25, 7, 7));
        elements.Add(new TextElement("X", 114, 26, 11, Bold: true));
        elements.Add(new TextElement("PRESUPUESTO Nº", 121, 26, 11, Bold: true));
        elements.Add(new TextElement(copy, 30, 15, 14, Bold: true, Color: TextColor.Red));
        elements.Add(new TextElement("Fecha: ........................................", 120, 45, 10, Bold: true));
        elements.Add(new TextElement("Señor/es: ...............................................................................................................", 27, 53, 10));
        elements.Add(new TextElement("Domicilio: ......................................................  Localidad: ..................................", 27, 61, 10));
        elements.Add(new LineElement(27, 69, 198, 69, Thin: true, Dotted: true));

        elements.Add(new RectangleElement(25, 72, 175, 8));
        elements.Add(new TextElement("CANTIDAD", 30, 74, 10, Bold: true));
        elements.Add(new TextElement("DETALLE", 82, 74, 10, Bold: true));
        elements.Add(new TextElement("PRECIO Unit.", 130, 74, 10, Bold: true));
        elements.Add(new TextElement("IMPORTE", 172, 74, 10, Bold: true));
        elements.Add(new LineElement(55, 72, 55, 260, Thin: true));
        elements.Add(new LineElement(125, 72, 125, 260, Thin: true));
        elements.Add(new LineElement(163, 72, 163, 260, Thin: true));
        for (var row = 1; row <= 22; row++)
        {
            var y = 80 + row * RowPitch;
            elements.Add(new LineElement(25, y, 200, y, Thin: true, Dotted: true));
        }

        elements.Add(new RectangleElement(25, 260, 175, 15));
        elements.Add(new LineElement(163, 260, 163, 275, Thin: true));
        elements.Add(new TextElement("TOTAL $", 125, 264, 10, Bold: true));
    }

    private static void DrawHeaderData(List<LayoutElement> elements, FiscalDocumentData data)
    {
        elements.Add(new TextElement(data.FormattedNumber, 165, 26, 12, Bold: true, Color: TextColor.Blue));
        if (!string.IsNullOrWhiteSpace(data.CustomerCode))
            elements.Add(new TextElement(data.CustomerCode, 30, 25, 14, Bold: true, Color: TextColor.Red));
        elements.Add(new TextElement(data.Date.ToString("dd/MM/yyyy", PrintCulture.Culture), 143, 44, 11));
        elements.Add(new TextElement(data.Customer.Name, 57, 52, 11, Bold: true));
        elements.Add(new TextElement(data.Customer.Address ?? "", 57, 60, 11));
        elements.Add(new TextElement(data.Customer.City ?? "", 117, 60, 11));
    }

    private static void DrawRows(List<LayoutElement> elements, IReadOnlyList<FiscalDocumentLayout.Row> rows)
    {
        var y = FirstRowY;
        foreach (var row in rows)
        {
            if (row.Line is { } line)
            {
                elements.Add(new TextElement(FiscalDocumentLayout.Money(line.Quantity), 53, y, 10, Alignment: TextAlignment.Right));
                elements.Add(new TextElement(FiscalDocumentLayout.Money(line.UnitPrice), 160, y, 10, Alignment: TextAlignment.Right));
                elements.Add(new TextElement(FiscalDocumentLayout.Money(line.Amount), 197, y, 10, Alignment: TextAlignment.Right));
            }
            elements.Add(new TextElement(row.Description, 57, y, 10));
            y += RowPitch;
        }
    }
}
