using PdfSharp.Drawing;
using PdfSharp.Pdf;
using QRCoder;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>
/// Draws laid-out fiscal document pages (see <see cref="FiscalDocumentLayout"/>) on A4 pages with PDFsharp.
/// Contains no layout decisions: every element is drawn where the layout put it.
/// </summary>
public sealed class FiscalDocumentPdfRenderer
{
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.WinAnsi);
    private static readonly XPen BoxPen = new(XColors.Black, 1.2);
    private static readonly XPen ThinPen = new(XColors.Black, 0.6);
    private static readonly XPen DottedPen = new(XColors.Black, 0.6) { DashStyle = XDashStyle.Dot };
    private static readonly object FontResolverLock = new();

    private readonly byte[]? _logo;

    public FiscalDocumentPdfRenderer(string logoPath) => _logo = LoadLogo(logoPath);

    public byte[] Render(string title, IReadOnlyList<FiscalDocumentPage> pages)
    {
        lock (FontResolverLock)
            DeliveryNoteFontResolver.Register();
        using var document = new PdfDocument();
        document.Info.Title = title;
        foreach (var layoutPage in pages)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromMillimeter(210);
            page.Height = XUnit.FromMillimeter(297);
            using var graphics = XGraphics.FromPdfPage(page);
            foreach (var element in layoutPage.Elements)
                Draw(graphics, element);
        }
        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    /// <summary>QR modules (true = dark) of the content, without quiet zone.</summary>
    public static bool[][] CreateQrModules(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix.Select(row => row.Cast<bool>().ToArray()).ToArray();
        // QRCoder may pad the matrix with a quiet zone: the finder patterns sit on the first/last dark row and column.
        var dark = matrix.SelectMany((row, y) => row.Select((value, x) => (value, x, y))).Where(module => module.value).ToList();
        var min = Math.Min(dark.Min(module => module.x), dark.Min(module => module.y));
        var max = Math.Max(dark.Max(module => module.x), dark.Max(module => module.y));
        return matrix.Skip(min).Take(max - min + 1).Select(row => row.Skip(min).Take(max - min + 1).ToArray()).ToArray();
    }

    private static void DrawQr(XGraphics graphics, QrElement qr)
    {
        // Vector modules (PDFsharp core cannot embed the 1-bit PNG QRCoder produces); one module of quiet zone around.
        var modules = CreateQrModules(qr.Url);
        var module = qr.Size / (modules.Length + 2);
        for (var row = 0; row < modules.Length; row++)
        {
            var column = 0;
            while (column < modules.Length)
            {
                if (!modules[row][column]) { column++; continue; }
                var start = column;
                while (column < modules.Length && modules[row][column]) column++;
                graphics.DrawRectangle(XBrushes.Black, Mm(qr.X + (start + 1) * module), Mm(qr.Y + (row + 1) * module), Mm((column - start) * module), Mm(module));
            }
        }
    }

    private void Draw(XGraphics graphics, LayoutElement element)
    {
        switch (element)
        {
            case TextElement text:
                DrawText(graphics, text);
                break;
            case LineElement line:
                graphics.DrawLine(line.Dotted ? DottedPen : line.Thin ? ThinPen : BoxPen, Mm(line.X1), Mm(line.Y1), Mm(line.X2), Mm(line.Y2));
                break;
            case RectangleElement rectangle when rectangle.Filled:
                graphics.DrawRectangle(XBrushes.Black, Mm(rectangle.X), Mm(rectangle.Y), Mm(rectangle.Width), Mm(rectangle.Height));
                break;
            case RectangleElement rectangle:
                graphics.DrawRectangle(BoxPen, Mm(rectangle.X), Mm(rectangle.Y), Mm(rectangle.Width), Mm(rectangle.Height));
                break;
            case LogoElement logo when _logo != null:
                using (var stream = new MemoryStream(_logo))
                using (var image = XImage.FromStream(stream))
                    graphics.DrawImage(image, Mm(logo.X), Mm(logo.Y), Mm(logo.Width), Mm(logo.Height));
                break;
            case QrElement qr:
                DrawQr(graphics, qr);
                break;
        }
    }

    private static void DrawText(XGraphics graphics, TextElement text)
    {
        var font = new XFont("Carlito", text.FontSize, text.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, FontOptions);
        var brush = text.White ? XBrushes.White : text.Color switch
        {
            TextColor.Red => XBrushes.Red,
            TextColor.Blue => XBrushes.Blue,
            _ => XBrushes.Black
        };
        var x = Mm(text.X);
        if (text.Alignment == TextAlignment.Right)
            x -= graphics.MeasureString(text.Text, font).Width;
        graphics.DrawString(text.Text, font, brush, new XPoint(x, Mm(text.Y)), XStringFormats.TopLeft);
    }

    private static byte[]? LoadLogo(string logoPath)
    {
        if (string.IsNullOrWhiteSpace(logoPath))
            return null;
        var path = Path.IsPathRooted(logoPath) ? logoPath : Path.Combine(AppContext.BaseDirectory, logoPath);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    private static double Mm(double millimetres) => XUnit.FromMillimeter(millimetres).Point;
}
