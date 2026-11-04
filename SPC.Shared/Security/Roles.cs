namespace SPC.Shared.Security;

/// <summary>
/// Application role names (S4). Single source of truth for API and Web.
/// </summary>
public static class Roles
{
    /// <summary>
    /// Everything, including user management.
    /// </summary>
    public const string Admin = "Admin";

    /// <summary>
    /// Read access plus creating, voiding and allocating business records.
    /// </summary>
    public const string Ventas = "Ventas";

    /// <summary>
    /// Read-only access.
    /// </summary>
    public const string Consulta = "Consulta";

    public static IReadOnlyList<string> All { get; } = [Admin, Ventas, Consulta];
}
