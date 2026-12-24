using System.Text.Json.Serialization;
using SPC.API.Services;
using SPC.Shared.Errors;

namespace SPC.API.Endpoints;

/// <summary>
/// Body of a business API error: the Spanish <see cref="Error"/> text clients always read, plus its stable
/// <see cref="Code"/> (see <see cref="BusinessErrorCodes"/>), the positional <see cref="Parameters"/> its text holds
/// and, for a list of errors, <see cref="Errors"/> with the parallel <see cref="Codes"/> and
/// <see cref="ErrorParameters"/>. Optional fields are omitted when empty, so the response only gains fields.
/// </summary>
public sealed record BusinessErrorResponse(
    string Error,
    string Code,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Parameters = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Errors = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Codes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<IReadOnlyList<string>>? ErrorParameters = null);

/// <summary>
/// Builds <see cref="BusinessErrorResponse"/> bodies so every business error carries its stable code (T7b). Exceptions
/// that carry a code (<see cref="IBusinessError"/>) keep it; any other exception gets
/// <see cref="BusinessErrorCodes.Unexpected"/> with its message untouched.
/// </summary>
public static class BusinessErrorResponses
{
    public static BusinessErrorResponse Of(string error, string code, params object?[] parameters) =>
        new(error, code, parameters.Length == 0 ? null : BusinessError.ToInvariantStrings(parameters));

    public static BusinessErrorResponse From(Exception exception) => exception switch
    {
        PaymentAllocationValidationException validation => new BusinessErrorResponse(
            validation.Message,
            validation.Code,
            validation.Parameters.Count == 0 ? null : validation.Parameters,
            validation.Errors,
            validation.Details.Select(detail => detail.Code).ToList(),
            validation.Details.Select(detail => detail.Parameters).ToList()),
        IBusinessError business => new BusinessErrorResponse(
            exception.Message, business.Code, business.Parameters.Count == 0 ? null : business.Parameters),
        _ => new BusinessErrorResponse(exception.Message, BusinessErrorCodes.Unexpected)
    };
}
