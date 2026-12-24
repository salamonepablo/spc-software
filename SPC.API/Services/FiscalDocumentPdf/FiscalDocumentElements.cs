namespace SPC.API.Services.FiscalDocumentPdf;

public enum TextAlignment { Left, Right }

public enum TextColor { Black, Red, Blue }

/// <summary>Drawing primitive of a laid-out page. Coordinates are legacy millimetres from the top-left of the A4 sheet.</summary>
public abstract record LayoutElement;

/// <summary>Text anchored at (X, Y); for <see cref="TextAlignment.Right"/>, X is the right edge.</summary>
public sealed record TextElement(
    string Text, double X, double Y, double FontSize, bool Bold = false,
    TextAlignment Alignment = TextAlignment.Left, bool White = false, TextColor Color = TextColor.Black) : LayoutElement;

public sealed record LineElement(double X1, double Y1, double X2, double Y2, bool Thin = false, bool Dotted = false) : LayoutElement;

public sealed record RectangleElement(double X, double Y, double Width, double Height, bool Filled = false) : LayoutElement;

public sealed record LogoElement(double X, double Y, double Width, double Height) : LayoutElement;

/// <summary>AFIP QR: a square of <see cref="Size"/> millimetres encoding <see cref="Url"/>.</summary>
public sealed record QrElement(double X, double Y, double Size, string Url) : LayoutElement;

/// <summary>One A4 page of one copy (ORIGINAL / DUPLICADO) of a fiscal document.</summary>
public sealed record FiscalDocumentPage(string CopyLabel, int PageInCopy, int PagesInCopy, IReadOnlyList<LayoutElement> Elements);
