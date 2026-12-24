using Microsoft.Extensions.Localization;

namespace SPC.Web.Localization;

/// <summary>
/// Validation messages of the request DTOs (customers, products). A validation attribute cannot call the localizer, so
/// its <c>ErrorMessage</c> is a resource name of the screen group ("Validation_CodeRequired"), optionally followed by
/// "|" and one argument ("Validation_MaxLength|{1}": the attribute fills in the maximum length). The pages translate
/// it when the message is shown; any message that is not a resource name (for example the framework's number parsing
/// text) is shown as it is.
/// </summary>
public static class ValidationMessageTexts
{
    private const char ArgumentSeparator = '|';

    /// <summary>The resource name of a message and its argument (null when it has none).</summary>
    public static (string Name, string? Argument) Find(string message)
    {
        var separator = message.IndexOf(ArgumentSeparator);
        return separator < 0
            ? (message, null)
            : (message[..separator], message[(separator + 1)..]);
    }

    /// <summary>The message in the language of the localizer; a message without a resource is returned as it is.</summary>
    public static string Translate(IStringLocalizer localizer, string message)
    {
        var (name, argument) = Find(message);
        var text = argument is null ? localizer[name] : localizer[name, argument];
        return text.ResourceNotFound ? message : text.Value;
    }
}
