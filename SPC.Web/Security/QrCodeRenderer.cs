using QRCoder;

namespace SPC.Web.Security;

/// <summary>
/// Renders the authenticator enrollment URI as a QR code image on the server (no third-party calls).
/// </summary>
public interface IQrCodeRenderer
{
    /// <summary>
    /// PNG as a <c>data:</c> URI for an <c>img</c> tag.
    /// </summary>
    string ToPngDataUri(string text);
}

public sealed class QrCodeRenderer : IQrCodeRenderer
{
    public string ToPngDataUri(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(5);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }
}
