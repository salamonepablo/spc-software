using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;
using SPC.Shared.Errors;
using SPC.Web.Services;

namespace SPC.Web.Localization;

/// <summary>
/// Shows business API errors in the user's language: the API sends a stable code (<see cref="BusinessErrorCodes"/>)
/// and its parameters, the Web looks up <c>ApiError_&lt;code with dots as underscores&gt;</c> in
/// <see cref="BusinessErrorsResource"/> (Spanish = the API text) and formats it with the parameters. A missing or
/// unknown code shows the API's own text, so an API ahead of the Web never hides its message.
/// </summary>
public static partial class BusinessErrorTexts
{
    /// <summary>Resource name of a code ("customers.not_found" is "ApiError_customers_not_found").</summary>
    public static string ResourceName(string code) => "ApiError_" + code.Replace('.', '_');

    /// <summary>
    /// The text to show for an API error. A list of errors (payment allocation rules) is translated item by item
    /// and joined with "; ", the way the API joins its texts.
    /// </summary>
    public static string Message(IStringLocalizer localizer, BusinessApiError? error, string? fallbackText)
    {
        if (error is null)
        {
            return string.IsNullOrWhiteSpace(fallbackText) ? Unexpected(localizer) : fallbackText;
        }

        if (error.Items.Count > 0 && error.Items.Any(item => !string.IsNullOrWhiteSpace(item.Code)))
        {
            return string.Join("; ", error.Items.Select(item => Lookup(localizer, item.Code, item.Parameters) ?? item.Text));
        }

        return Lookup(localizer, error.Code, error.Parameters) ?? error.Text;
    }

    /// <summary>
    /// A warning that carries a code and the API text (the current account guardrails); the API text when the code is
    /// missing or unknown.
    /// </summary>
    public static string? Warning(IStringLocalizer localizer, string? code, string? apiText, params object[] parameters) =>
        LookupWith(localizer, code, parameters.Select(CountOrValue).ToArray()) ?? apiText;

    /// <summary>Whole numbers (counts) are shown with the language's thousands separator.</summary>
    private static object CountOrValue(object value) =>
        value is int or long ? string.Format(CultureInfo.CurrentCulture, "{0:N0}", value) : value;

    /// <summary>
    /// The text to show for a rejected call: translated by code when the API sent one, otherwise the API's own text;
    /// null when the API sent no text at all (the caller shows its own generic message).
    /// </summary>
    public static string? Message<T>(IStringLocalizer localizer, ApiResult<T> result) =>
        result.BusinessError is { } error ? Message(localizer, error, result.Error) : result.Error;

    public static string Unexpected(IStringLocalizer localizer) =>
        LookupWith(localizer, BusinessErrorCodes.Unexpected, []) ?? "No se pudo completar la operación. Intente nuevamente.";

    /// <summary>The translated text; null (so the caller shows the API text) when the code is unknown or a parameter cannot be shown.</summary>
    private static string? Lookup(IStringLocalizer localizer, string? code, IReadOnlyList<string> parameters)
    {
        var arguments = new object[parameters.Count];
        for (var index = 0; index < arguments.Length; index++)
        {
            if (!TryLocalize(parameters[index], out arguments[index]))
            {
                return null;
            }
        }

        return LookupWith(localizer, code, arguments);
    }

    private static string? LookupWith(IStringLocalizer localizer, string? code, object[] arguments)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var text = localizer[ResourceName(code), arguments];
        return text.ResourceNotFound ? null : text.Value;
    }

    /// <summary>
    /// Amounts arrive as culture independent "1234.50" strings; they are shown with the language's number format.
    /// Everything else (ids, names, codes) is shown as sent.
    /// </summary>
    private static bool TryLocalize(string parameter, out object argument)
    {
        argument = parameter;
        if (!AmountPattern().IsMatch(parameter))
        {
            return true;
        }

        // An amount beyond decimal range is not a real amount: the caller falls back to the API text.
        if (!decimal.TryParse(parameter, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return false;
        }

        argument = amount.ToString("N2", CultureInfo.CurrentCulture);
        return true;
    }

    [GeneratedRegex(@"^-?\d+\.\d{2}$")]
    private static partial Regex AmountPattern();
}
