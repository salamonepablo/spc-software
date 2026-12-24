using System.Text.Json;

namespace SPC.Web.Services;

/// <summary>
/// One error of a list of business errors: the Spanish API text, its stable code and the positional parameters the
/// text holds. The Web translates it by code (see <c>BusinessErrorTexts</c>).
/// </summary>
public sealed record BusinessApiErrorItem(string Text, string? Code, IReadOnlyList<string> Parameters);

/// <summary>
/// A business API error as the API sends it (T7b): <c>error</c> (Spanish text, always read), <c>code</c> and
/// <c>parameters</c> (both optional, so an older API or an unknown error still works) and, for a list of errors,
/// <c>errors</c> with the parallel <c>codes</c> and <c>errorParameters</c>.
/// </summary>
public sealed record BusinessApiError(
    string Text,
    string? Code,
    IReadOnlyList<string> Parameters,
    IReadOnlyList<BusinessApiErrorItem> Items)
{
    /// <summary>
    /// Reads an error body; null when it is not JSON or has no <c>error</c> text. Tolerant on purpose: a malformed
    /// optional field is ignored instead of hiding the API text.
    /// </summary>
    public static BusinessApiError? Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !TryText(root, "error", out var text) || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            TryText(root, "code", out var code);
            var texts = ListOf(root, "errors", element => element.ValueKind == JsonValueKind.String ? element.GetString() : null);
            var codes = ListOf(root, "codes", element => element.ValueKind == JsonValueKind.String ? element.GetString() : null);
            var itemParameters = ListOf(root, "errorParameters", element => (IReadOnlyList<string>)StringsOf(element));
            var items = texts
                .Select((itemText, index) => new BusinessApiErrorItem(
                    itemText ?? string.Empty,
                    index < codes.Count ? codes[index] : null,
                    index < itemParameters.Count ? itemParameters[index] ?? [] : []))
                .ToList();
            return new BusinessApiError(text, string.IsNullOrWhiteSpace(code) ? null : code, root.TryGetProperty("parameters", out var parameters) ? StringsOf(parameters) : [], items);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryText(JsonElement root, string name, out string? text)
    {
        text = null;
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        text = element.GetString();
        return true;
    }

    private static List<T?> ListOf<T>(JsonElement root, string name, Func<JsonElement, T?> read) =>
        root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Array
            ? element.EnumerateArray().Select(read).ToList()
            : [];

    private static List<string> StringsOf(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array
            ? element.EnumerateArray()
                .Where(item => item.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : item.GetRawText())
                .ToList()
            : [];
}
