using SPC.API.Contracts.Auth;

namespace SPC.API.Services.Security;

/// <summary>
/// Builds <see cref="AuthErrorResponse"/> bodies so every auth and users error carries its stable code.
/// </summary>
public static class AuthErrorResponses
{
    public static AuthErrorResponse Of(string error, string code, IReadOnlyList<ErrorDetail>? details = null) =>
        details is { Count: > 0 }
            ? new AuthErrorResponse(
                error,
                details.Select(detail => detail.Text).ToList(),
                code,
                details.Select(detail => detail.Code).ToList(),
                details.Select(detail => detail.Parameter).ToList())
            : new AuthErrorResponse(error, Code: code);

    public static AuthErrorResponse Of(ErrorDetail detail) => new(detail.Text, Code: detail.Code);
}
