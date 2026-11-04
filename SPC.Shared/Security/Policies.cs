namespace SPC.Shared.Security;

/// <summary>
/// Authorization policy names (S4). Every policy except the auth self-service routes also rejects a user that
/// must change the password.
/// </summary>
public static class Policies
{
    /// <summary>
    /// Consulta, Ventas or Admin. Fallback policy: every endpoint without explicit metadata requires it.
    /// </summary>
    public const string ReadAccess = "ReadAccess";

    /// <summary>
    /// Ventas or Admin. Required by every non-GET business endpoint.
    /// </summary>
    public const string WriteAccess = "WriteAccess";

    /// <summary>
    /// Admin only (user management).
    /// </summary>
    public const string AdminOnly = "AdminOnly";
}
