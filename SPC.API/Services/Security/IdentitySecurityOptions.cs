namespace SPC.API.Services.Security;

/// <summary>
/// Password and lockout policy (S2), bound from Security:Identity.
/// </summary>
public class IdentitySecurityOptions
{
    public const string SectionName = "Security:Identity";

    public int PasswordRequiredLength { get; set; } = 12;
    public bool PasswordRequireUppercase { get; set; } = true;
    public bool PasswordRequireLowercase { get; set; } = true;
    public bool PasswordRequireDigit { get; set; } = true;
    public bool PasswordRequireNonAlphanumeric { get; set; }

    public int LockoutMaxFailedAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
}

/// <summary>
/// First-admin bootstrap settings (S8), bound from Security:Bootstrap.
/// Provide through environment variables and remove them after the first start.
/// </summary>
public class AdminBootstrapOptions
{
    public const string SectionName = "Security:Bootstrap";

    public string? AdminUserName { get; set; }
    public string? AdminPassword { get; set; }
    public string? AdminDisplayName { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AdminUserName) && !string.IsNullOrWhiteSpace(AdminPassword);
}
