using System.Globalization;
using Microsoft.Extensions.Options;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SPC.API.Contracts.Payments;
using SPC.Shared.Formatting;

namespace SPC.API.Services;

/// <summary>
/// Draws the legacy receipt (FormVerPagoFactura ImprimirReciboE / ImprimirReciboX) on one A4 page.
/// Coordinates are the legacy millimetres.
/// </summary>
public sealed class PaymentReceiptPdfService : IPaymentReceiptPdfService
{
    private const int WordsLineLength = 50;
    private static readonly CultureInfo AmountCulture = PrintCulture.Culture;
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.WinAnsi);
    private static readonly XPen BoxPen = new(XColors.Black, 1.2);
    private static readonly object FontResolverLock = new();

    private readonly CompanyPrintOptions _company;
    private readonly byte[]? _logo;

    public PaymentReceiptPdfService(IOptions<CompanyPrintOptions> company)
    {
        _company = company.Value;
        _logo = LoadLogo(_company.LogoPath);
    }

    public byte[] Create(PaymentReceiptResponse receipt, ReceiptFormat format)
    {
        lock (FontResolverLock)
            DeliveryNoteFontResolver.Register();
        using var document = new PdfDocument();
        document.Info.Title = string.Create(AmountCulture, $"Recibo {receipt.FormattedNumber}");
        var page = document.AddPage();
        page.Width = XUnit.FromMillimeter(210);
        page.Height = XUnit.FromMillimeter(297);
        using (var graphics = XGraphics.FromPdfPage(page))
            Draw(graphics, receipt, format);
        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    private void Draw(XGraphics graphics, PaymentReceiptResponse receipt, ReceiptFormat format)
    {
        var official = format == ReceiptFormat.Official;
        var regular10 = Font(10);
        var bold10 = Font(10, bold: true);
        var regular12 = Font(12);

        DrawHeader(graphics, receipt, official);
        DrawCustomerBox(graphics, receipt, official, regular10, bold10);

        // Web band
        DrawRectangle(graphics, 10, 78, 200, 85);
        if (official)
            Centered(graphics, $"*** {_company.Website} ***", bold10, 10, 80, 200);

        // Detail box
        DrawRectangle(graphics, 10, 90, 200, 240);
        Line(graphics, 10, 97, 200, 97);
        Centered(graphics, "DETALLE DEL RECIBO", bold10, 10, 92, 200);
        var y = 110d;
        foreach (var line in PaymentReceiptLayout.BuildLines(format, receipt.Details))
        {
            Text(graphics, $"* {line.Label}:", regular10, 32, y);
            RightAligned(graphics, Money(line.Amount), regular10, 105, y);
            y += 10;
        }

        if (!string.IsNullOrWhiteSpace(receipt.Notes))
        {
            var notesY = Math.Max(185, y + 5);
            foreach (var notesLine in PaymentReceiptLayout.Wrap($"Obs.: {receipt.Notes.Trim().ToUpper(AmountCulture)}", 95))
            {
                Text(graphics, notesLine, regular10, 20, notesY);
                notesY += 5;
            }
        }

        // Total box
        Line(graphics, 130, 240, 130, 262);
        Line(graphics, 200, 240, 200, 262);
        Fill(graphics, 130, 262, 200, 270);
        Text(graphics, "TOTAL:", regular12, 135, 263.5, XBrushes.White);
        RightAligned(graphics, Money(receipt.TotalAmount), regular12, 198, 263.5, XBrushes.White);

        // Amount in words
        Fill(graphics, 10, 245, 55, 250);
        Text(graphics, "RECIBIMOS PESOS:", regular12, 12, 245.2, XBrushes.White);
        var wordsY = 253d;
        foreach (var wordsLine in PaymentReceiptLayout.Wrap(SpanishAmountInWords.Format(receipt.TotalAmount).ToUpper(AmountCulture), WordsLineLength))
        {
            Text(graphics, wordsLine, regular10, 12, wordsY);
            wordsY += 5;
        }
    }

    private void DrawHeader(XGraphics graphics, PaymentReceiptResponse receipt, bool official)
    {
        var regular12 = Font(12);
        Text(graphics, "ORIGINAL", regular12, 15, 2);
        Line(graphics, 10, 7, 200, 7);
        if (official)
        {
            if (_logo != null)
            {
                using var stream = new MemoryStream(_logo);
                using var image = XImage.FromStream(stream);
                graphics.DrawImage(image, Mm(10), Mm(9), Mm(40), Mm(10));
            }
            Text(graphics, "RECIBO OFICIAL", Font(12, bold: true), 85, 14);
        }
        else
        {
            Text(graphics, "RECIBO X", Font(14, bold: true), 90, 14);
        }

        Text(graphics, receipt.FormattedNumber, regular12, 150, 9);
        Text(graphics, string.Create(AmountCulture, $"Fecha: {receipt.PaymentDate:dd/MM/yyyy}"), regular12, 150, 16);

        if (official)
        {
            var fiscal = Font(9);
            Text(graphics, $"C.U.I.T N° {_company.Cuit}", fiscal, 150, 23);
            Text(graphics, $"Ing.Brutos N° {_company.GrossIncomeNumber}", fiscal, 150, 27);
            Text(graphics, $"Inicio de Actividades: {_company.ActivityStartDate}", fiscal, 150, 31);
            Text(graphics, _company.VatCondition, fiscal, 150, 35);

            var companyFont = Font(10, bold: true);
            Text(graphics, _company.Name, companyFont, 12, 20);
            Text(graphics, _company.AddressLine, companyFont, 12, 24.5);
            Text(graphics, _company.ProvinceLine, companyFont, 12, 29);
            Text(graphics, $"Tel. {_company.Phone}", companyFont, 12, 33.5);
        }

        Line(graphics, 10, 42, 200, 42);
    }

    private static void DrawCustomerBox(XGraphics graphics, PaymentReceiptResponse receipt, bool official, XFont regular, XFont bold)
    {
        DrawRectangle(graphics, 10, 47, 200, 75);
        Text(graphics, "Señor(es):", bold, 15, 48);
        Text(graphics, receipt.CustomerName, regular, 35, 48);
        if (official)
        {
            Text(graphics, "C.U.I.T N°:", bold, 130, 48);
            Text(graphics, receipt.CustomerCuit ?? "", regular, 150, 48);
        }
        Text(graphics, "Domicilio:", bold, 15, 55);
        Text(graphics, receipt.CustomerAddress ?? "", regular, 35, 55);
        Text(graphics, "Localidad:", bold, 15, 62);
        Text(graphics, receipt.CustomerCity ?? "", regular, 35, 62);
        Text(graphics, "Teléfono:", bold, 130, 62);
        Text(graphics, receipt.CustomerPhone ?? "", regular, 150, 62);
        if (official)
        {
            Text(graphics, "I.V.A:", bold, 15, 69);
            Text(graphics, receipt.CustomerTaxCondition ?? "", regular, 35, 69);
        }
    }

    private static byte[]? LoadLogo(string logoPath)
    {
        if (string.IsNullOrWhiteSpace(logoPath))
            return null;
        var path = Path.IsPathRooted(logoPath) ? logoPath : Path.Combine(AppContext.BaseDirectory, logoPath);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    private static string Money(decimal amount) => "$ " + amount.ToString("N2", AmountCulture);

    private static XFont Font(double size, bool bold = false) =>
        new("Carlito", size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, FontOptions);

    private static double Mm(double millimetres) => XUnit.FromMillimeter(millimetres).Point;

    private static void Text(XGraphics graphics, string text, XFont font, double x, double y, XBrush? brush = null) =>
        graphics.DrawString(text, font, brush ?? XBrushes.Black, new XPoint(Mm(x), Mm(y)), XStringFormats.TopLeft);

    private static void RightAligned(XGraphics graphics, string text, XFont font, double right, double y, XBrush? brush = null)
    {
        var width = graphics.MeasureString(text, font).Width;
        graphics.DrawString(text, font, brush ?? XBrushes.Black, new XPoint(Mm(right) - width, Mm(y)), XStringFormats.TopLeft);
    }

    private static void Centered(XGraphics graphics, string text, XFont font, double left, double y, double right)
    {
        var width = graphics.MeasureString(text, font).Width;
        graphics.DrawString(text, font, XBrushes.Black, new XPoint((Mm(left) + Mm(right) - width) / 2, Mm(y)), XStringFormats.TopLeft);
    }

    private static void Line(XGraphics graphics, double x1, double y1, double x2, double y2) =>
        graphics.DrawLine(BoxPen, Mm(x1), Mm(y1), Mm(x2), Mm(y2));

    private static void DrawRectangle(XGraphics graphics, double x1, double y1, double x2, double y2) =>
        graphics.DrawRectangle(BoxPen, Mm(x1), Mm(y1), Mm(x2 - x1), Mm(y2 - y1));

    private static void Fill(XGraphics graphics, double x1, double y1, double x2, double y2) =>
        graphics.DrawRectangle(XBrushes.Black, Mm(x1), Mm(y1), Mm(x2 - x1), Mm(y2 - y1));
}
