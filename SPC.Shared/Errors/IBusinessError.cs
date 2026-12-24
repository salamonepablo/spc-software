namespace SPC.Shared.Errors;

/// <summary>
/// Implemented by the exceptions that carry a business error code, so the API can add <c>code</c> and
/// <c>parameters</c> to the response without parsing the message.
/// </summary>
public interface IBusinessError
{
    string Code { get; }

    IReadOnlyList<string> Parameters { get; }
}
