using System.Globalization;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>
/// Pure layout of an A4 fiscal document as in the legacy FormImpriir.frm (invoice A/B): no PDF library involved,
/// so every position, text and format is unit-testable. Each copy starts on a new page (S7).
/// </summary>
public static class FiscalDocumentLayout
{
    public static readonly IReadOnlyList<string> DefaultCopies = ["ORIGINAL", "DUPLICADO"];

    /// <summary>Printed rows that fit in the detail box of one page.</summary>
    public const int RowsPerPage = 22;

    /// <summary>Maximum characters of a description row.</summary>
    public const int DescriptionWidth = 46;

    private const double FirstRowY = 99;
    private const double RowPitch = 6;
    private const string ContinuationNote = "Continúa en la página siguiente";
    private const string ConsumerFinalLegend = "«Orientación al Consumidor Provincia de Buenos Aires 148»";
    private const string TransparencyTitle = "Régimen de Transparencia Fiscal al Consumidor (Ley 27.743)";

    /// <summary>Legacy "Leyenda para Monotributo" (FormImpriir, FormImprimirNC, FormImprimirND): letter A, customer condition "MO".</summary>
    private static readonly string[] MonotributoLegendLines =
    [
        "El crédito fiscal discriminado en el presente comprobante, solo podrá ser",
        "computado a efectos del Régimen de Sostenimiento e Inclusión Fiscal",
        "para Pequeños Contribuyentes de la Ley Nº 27.618"
    ];

    private static readonly CultureInfo Culture = PrintCulture.Culture;

    public static IReadOnlyList<FiscalDocumentPage> Build(FiscalDocumentData data, CompanyPrintOptions company, IReadOnlyList<string>? copies = null)
    {
        if (!data.IsFiscal)
            return QuoteLayout.Build(data, copies ?? DefaultCopies);
        var rows = BuildRows(data.Lines);
        var chunks = rows.Count == 0 ? [new List<Row>()] : rows.Chunk(RowsPerPage).Select(chunk => chunk.ToList()).ToList();
        var pages = new List<FiscalDocumentPage>();
        foreach (var copy in copies ?? DefaultCopies)
        {
            for (var index = 0; index < chunks.Count; index++)
            {
                var elements = new List<LayoutElement>();
                DrawHeader(elements, data, company, copy);
                DrawCustomerAndConditions(elements, data);
                DrawDetailFrame(elements);
                DrawRows(elements, chunks[index]);
                var isLast = index == chunks.Count - 1;
                if (isLast)
                    DrawFooter(elements, data, company);
                else
                    elements.Add(new TextElement(ContinuationNote, 135, 244, 9, Bold: true));
                pages.Add(new FiscalDocumentPage(copy, index + 1, chunks.Count, elements));
            }
        }
        return pages;
    }

    public static string Money(decimal amount) => amount.ToString("N2", Culture);

    private static void DrawHeader(List<LayoutElement> elements, FiscalDocumentData data, CompanyPrintOptions company, string copy)
    {
        elements.Add(new TextElement(copy, 15, 2, 12));
        elements.Add(new LineElement(10, 7, 200, 7));
        elements.Add(new LogoElement(10, 9, 40, 10));
        elements.Add(new TextElement(data.Title, 88, 9, 12, Bold: true));

        elements.Add(new RectangleElement(93, 17, 9, 8));
        elements.Add(new TextElement(data.Letter, 95, 16, 20));
        elements.Add(new TextElement(string.Create(Culture, $"Código {data.AfipCode:00}"), 94, 23, 5, Bold: true));

        elements.Add(new TextElement($"N°: {data.FormattedNumber}", 150, 9, 12));
        elements.Add(new TextElement(string.Create(Culture, $"Fecha: {data.Date:dd/MM/yyyy}"), 150, 16, 12));
        elements.Add(new TextElement($"C.U.I.T N° {company.Cuit}", 150, 23, 9));
        elements.Add(new TextElement($"Ing.Brutos N° {company.GrossIncomeNumber}", 150, 27, 9));
        elements.Add(new TextElement($"Inicio de Actividades: {company.ActivityStartDate}", 150, 31, 9));
        elements.Add(new TextElement(company.VatCondition, 150, 35, 9));

        elements.Add(new TextElement(company.Name, 12, 20, 10, Bold: true));
        elements.Add(new TextElement(company.AddressLine, 12, 24.5, 10, Bold: true));
        elements.Add(new TextElement(company.ProvinceLine, 12, 29, 10, Bold: true));
        elements.Add(new TextElement($"Tel. {company.Phone}", 12, 33.5, 10, Bold: true));
        elements.Add(new LineElement(10, 42, 200, 42));
    }

    private static void DrawCustomerAndConditions(List<LayoutElement> elements, FiscalDocumentData data)
    {
        var customer = data.Customer;
        elements.Add(new RectangleElement(10, 47, 190, 28));
        elements.Add(new TextElement("Señor(es):", 15, 48, 10, Bold: true));
        elements.Add(new TextElement(customer.Name, 35, 48, 10));
        if (!string.IsNullOrWhiteSpace(customer.TaxId))
        {
            elements.Add(new TextElement(customer.TaxIdLabel, 130, 48, 10, Bold: true));
            elements.Add(new TextElement(customer.TaxId, 150, 48, 10));
        }
        elements.Add(new TextElement("Domicilio:", 15, 55, 10, Bold: true));
        elements.Add(new TextElement(customer.Address ?? "", 35, 55, 10));
        elements.Add(new TextElement("Localidad:", 15, 62, 10, Bold: true));
        elements.Add(new TextElement(customer.City ?? "", 35, 62, 10));
        elements.Add(new TextElement("Teléfono:", 130, 62, 10, Bold: true));
        elements.Add(new TextElement(customer.Phone ?? "", 150, 62, 10));
        elements.Add(new TextElement("I.V.A:", 15, 69, 10, Bold: true));
        elements.Add(new TextElement(customer.VatCondition ?? "", 35, 69, 10));

        elements.Add(new RectangleElement(10, 78, 190, 7));
        elements.Add(new TextElement("Condiciones de Venta:", 15, 80, 10, Bold: true));
        elements.Add(new TextElement(data.SaleCondition ?? "", 55, 80, 10));
        if (!string.IsNullOrWhiteSpace(data.DeliveryNoteReference))
        {
            elements.Add(new TextElement(data.ReferenceLabel, 130, 80, 10, Bold: true));
            elements.Add(new TextElement(data.DeliveryNoteReference, 150, 80, 10));
        }
    }

    private static void DrawDetailFrame(List<LayoutElement> elements)
    {
        elements.Add(new RectangleElement(10, 90, 190, 150));
        elements.Add(new LineElement(10, 97, 200, 97));
        elements.Add(new TextElement("CANTIDAD", 18, 92, 8, Bold: true));
        elements.Add(new LineElement(40, 91, 40, 240, Thin: true));
        elements.Add(new TextElement("DETALLE", 70, 92, 8, Bold: true));
        elements.Add(new LineElement(130, 91, 130, 240, Thin: true));
        elements.Add(new TextElement("UNITARIO", 140, 92, 8, Bold: true));
        elements.Add(new LineElement(165, 91, 165, 240, Thin: true));
        elements.Add(new TextElement("IMPORTE", 175, 92, 8, Bold: true));
    }

    private static void DrawRows(List<LayoutElement> elements, IReadOnlyList<Row> rows)
    {
        var y = FirstRowY;
        foreach (var row in rows)
        {
            if (row.Line is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line.Unit))
                    elements.Add(new TextElement(line.Unit.Trim(), 12, y + 1, 8));
                elements.Add(new TextElement(Money(line.Quantity), 38, y, 10, Alignment: TextAlignment.Right));
                elements.Add(new TextElement(Money(line.UnitPrice), 163, y, 10, Alignment: TextAlignment.Right));
                elements.Add(new TextElement(Money(line.Amount), 198, y, 10, Alignment: TextAlignment.Right));
            }
            elements.Add(new TextElement(row.Description, 42, y, 10));
            y += RowPitch;
        }
    }

    private static void DrawFooter(List<LayoutElement> elements, FiscalDocumentData data, CompanyPrintOptions company)
    {
        var totals = data.Totals;
        if (!string.IsNullOrWhiteSpace(data.Clarification))
        {
            var y = 230d;
            foreach (var line in Wrap(data.Clarification.Trim(), 60).Take(2))
            {
                elements.Add(new TextElement(line, 42, y, 8));
                y += 4;
            }
        }

        elements.Add(new LineElement(130, 240, 130, 262));
        elements.Add(new LineElement(200, 240, 200, 262));
        if (data.ItemizesVat)
        {
            elements.Add(new TextElement("Sub Total:", 135, 245, 10));
            elements.Add(new TextElement(Money(totals.Subtotal), 198, 245, 10, Alignment: TextAlignment.Right));
            elements.Add(new TextElement(string.Create(Culture, $"I.V.A. {totals.VatPercent:0.##}%:"), 135, 250, 10));
            elements.Add(new TextElement(Money(totals.VatAmount), 198, 250, 10, Alignment: TextAlignment.Right));
            if (totals.IibbAmount > 0)
            {
                elements.Add(new TextElement(string.Create(Culture, $"Per.IIBB: {totals.IibbPercent:0.##}%:"), 135, 255, 10));
                elements.Add(new TextElement(Money(totals.IibbAmount), 198, 255, 10, Alignment: TextAlignment.Right));
            }
        }
        else
        {
            elements.Add(new TextElement("Sub Total:", 135, 245, 10));
            // Legacy FormImpriir (letter B) prints the document total as "Sub Total".
            elements.Add(new TextElement(Money(totals.Total), 198, 245, 10, Alignment: TextAlignment.Right));
            elements.Add(new TextElement(TransparencyTitle, 40, 241, 8, Bold: true));
            elements.Add(new LineElement(40, 245, 125, 245, Thin: true));
            elements.Add(new TextElement($"IVA Contenido: $ {Money(totals.IncludedVat)}", 40, 246, 8));
        }

        elements.Add(new RectangleElement(130, 262, 70, 8, Filled: true));
        elements.Add(new TextElement("TOTAL:", 135, 264, 12, White: true));
        elements.Add(new TextElement(Money(totals.Total), 198, 264, 12, Alignment: TextAlignment.Right, White: true));

        if (data.ItemizesVat && data.Customer.IsMonotributo)
        {
            elements.Add(new TextElement(MonotributoLegendLines[0], 40, 242, 7));
            elements.Add(new TextElement(MonotributoLegendLines[1], 40, 245, 7));
            elements.Add(new TextElement(MonotributoLegendLines[2], 40, 248, 7));
        }

        elements.Add(new TextElement($"C.A.E: {data.Cae}", 45, 255, 10, Bold: true));
        if (data.CaeExpirationDate is { } expiration)
            elements.Add(new TextElement(string.Create(Culture, $"Fecha Vencimiento C.A.E: {expiration:dd/MM/yyyy}"), 45, 260, 10, Bold: true));

        elements.Add(new QrElement(15, 245, 23, AfipQrPayload.BuildUrl(
            company.Cuit, data.PointOfSale, data.AfipCode, data.Number, data.Date, totals.Total, data.Cae ?? "")));

        if (!data.ItemizesVat && data.Customer.IsConsumerFinal)
            elements.Add(new TextElement(ConsumerFinalLegend, 15, 274, 8));
    }

    internal static List<Row> BuildRows(IReadOnlyList<FiscalDocumentLine> lines, int descriptionWidth = DescriptionWidth)
    {
        var rows = new List<Row>();
        foreach (var line in lines)
        {
            var parts = Wrap(line.Description ?? "", descriptionWidth);
            if (parts.Count == 0)
                parts.Add("");
            rows.Add(new Row(parts[0], line));
            rows.AddRange(parts.Skip(1).Select(part => new Row(part, null)));
        }
        return rows;
    }

    /// <summary>Splits text on spaces into lines of at most <paramref name="maxLength"/> characters (long words are cut).</summary>
    internal static List<string> Wrap(string text, int maxLength)
    {
        var lines = new List<string>();
        var current = "";
        foreach (var rawWord in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var word = rawWord;
            while (word.Length > maxLength)
            {
                if (current.Length > 0) { lines.Add(current); current = ""; }
                lines.Add(word[..maxLength]);
                word = word[maxLength..];
            }
            var candidate = current.Length == 0 ? word : $"{current} {word}";
            if (candidate.Length > maxLength)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = candidate;
            }
        }
        if (current.Length > 0)
            lines.Add(current);
        return lines;
    }

    internal sealed record Row(string Description, FiscalDocumentLine? Line);
}
