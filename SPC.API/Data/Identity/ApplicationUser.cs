using Microsoft.AspNetCore.Identity;

namespace SPC.API.Data.Identity;

/// <summary>
/// SPC user account stored by ASP.NET Core Identity (schema auth).
/// </summary>
public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Optional link to a business SalesRep. No foreign key: it lives in another DbContext.
    /// </summary>
    public int? SalesRepId { get; set; }

    /// <summary>
    /// When true the user must change the password on next login (S8 bootstrap, admin resets).
    /// </summary>
    public bool MustChangePassword { get; set; }

    /// <summary>
    /// Preferred UI language ("es-AR" or "en-US", see <c>SupportedLanguages</c>); null follows the browser.
    /// </summary>
    public string? PreferredLanguage { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
