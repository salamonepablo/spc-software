using System.Security.Claims;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

/// <summary>
/// Acting user read from the authenticated principal of the current HTTP request (JWT claims sub and name).
/// </summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string? UserId => FindClaim(SpcClaimTypes.UserId);

    public string? UserName => FindClaim(SpcClaimTypes.UserName);

    private string? FindClaim(string claimType)
    {
        var principal = httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
            return null;

        var value = principal.FindFirstValue(claimType);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
