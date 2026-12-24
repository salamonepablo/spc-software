using System.Globalization;

namespace SPC.Shared.Errors;

/// <summary>
/// A business error with its stable <see cref="Code"/>, the Spanish <see cref="Message"/> the API has always sent and
/// the positional <see cref="Parameters"/> the message contains (the <c>{0}</c>, <c>{1}</c> of the translated text).
/// </summary>
public sealed record BusinessError(string Code, string Message, IReadOnlyList<string> Parameters)
{
    public BusinessError(string code, string message, params object?[] parameters)
        : this(code, message, ToInvariantStrings(parameters))
    {
    }

    /// <summary>Parameters as the API sends them: culture independent (amounts "1234.50", numbers "7").</summary>
    public static IReadOnlyList<string> ToInvariantStrings(IEnumerable<object?> values) =>
        values.Select(value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty).ToList();
}
