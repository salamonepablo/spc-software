namespace SPC.Web.Security;

/// <summary>
/// Open-redirect protection: only app-relative paths ("/..." but not "//" or "/\") are honored as return URLs.
/// </summary>
public static class LocalReturnUrl
{
    public const string Default = "/";

    public static bool IsLocal(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url[0] != '/')
        {
            return false;
        }

        if (url.Length > 1 && (url[1] == '/' || url[1] == '\\'))
        {
            return false;
        }

        return !url.Any(char.IsControl);
    }

    public static string Sanitize(string? url) => IsLocal(url) ? url! : Default;
}
