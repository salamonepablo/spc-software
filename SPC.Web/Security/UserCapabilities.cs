using System.Security.Claims;
using SPC.Shared.Security;

namespace SPC.Web.Security;

/// <summary>
/// What the signed-in user may do in the UI (S4). The API remains the real enforcement; this only hides actions.
/// The Web authorization policies use the same role sets.
/// </summary>
public sealed record UserCapabilities(
    bool IsAuthenticated,
    string DisplayName,
    bool MustChangePassword,
    bool CanWrite,
    bool CanManageUsers)
{
    public static IReadOnlyList<string> WriteRoles { get; } = [Roles.Ventas, Roles.Admin];

    public static IReadOnlyList<string> AdminRoles { get; } = [Roles.Admin];

    public static UserCapabilities From(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return new UserCapabilities(false, string.Empty, false, false, false);
        }

        var roles = user.FindAll(SpcClaimTypes.Role).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var mustChange = user.HasClaim(SpcClaimTypes.MustChangePassword, "true");
        var displayName = user.FindFirstValue(SpcClaimTypes.DisplayName)
            ?? user.FindFirstValue(SpcClaimTypes.UserName)
            ?? string.Empty;
        return new UserCapabilities(
            true,
            displayName,
            mustChange,
            !mustChange && WriteRoles.Any(roles.Contains),
            !mustChange && AdminRoles.Any(roles.Contains));
    }
}
