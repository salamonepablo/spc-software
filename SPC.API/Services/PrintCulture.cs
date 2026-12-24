using System.Globalization;

namespace SPC.API.Services;

/// <summary>
/// Culture of every printed commercial document: always Spanish (Argentina), whatever the user's language
/// or the host/thread culture (S3).
/// </summary>
public static class PrintCulture
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("es-AR");
}
