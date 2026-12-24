using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SPC.API.Services.FiscalDocumentPdf;

/// <summary>
/// AFIP/ARCA electronic voucher QR (RG 4892): base64 JSON in the <c>p</c> parameter of the AFIP URL.
/// The buyer document (tipoDocRec/nroDocRec) is omitted for now (S7).
/// </summary>
public static class AfipQrPayload
{
    public const string BaseUrl = "https://www.afip.gob.ar/fe/qr/?p=";

    public static string BuildUrl(string issuerCuit, int pointOfSale, int voucherType, long number, DateTime date, decimal total, string cae)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("ver", 1);
            writer.WriteString("fecha", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            writer.WriteNumber("cuit", ParseDigits(issuerCuit));
            writer.WriteNumber("ptoVta", pointOfSale);
            writer.WriteNumber("tipoCmp", voucherType);
            writer.WriteNumber("nroCmp", number);
            writer.WriteNumber("importe", total);
            writer.WriteString("moneda", "PES");
            writer.WriteNumber("ctz", 1);
            writer.WriteString("tipoCodAut", "E");
            writer.WriteNumber("codAut", ParseDigits(cae));
            writer.WriteEndObject();
        }

        return BaseUrl + Uri.EscapeDataString(Convert.ToBase64String(stream.ToArray()));
    }

    /// <summary>Decodes the JSON carried by a URL built by <see cref="BuildUrl"/>.</summary>
    public static string DecodeJson(string url)
    {
        var encoded = url[BaseUrl.Length..];
        return Encoding.UTF8.GetString(Convert.FromBase64String(Uri.UnescapeDataString(encoded)));
    }

    private static long ParseDigits(string value)
    {
        var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
    }
}
