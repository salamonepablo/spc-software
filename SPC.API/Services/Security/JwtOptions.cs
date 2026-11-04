using System.Text;
using Microsoft.Extensions.Options;

namespace SPC.API.Services.Security;

/// <summary>
/// Access/refresh token settings (S5), bound from Security:Jwt.
/// The signing key comes from environment variables or user-secrets (Security__Jwt__SigningKey).
/// </summary>
public class JwtOptions
{
    public const string SectionName = "Security:Jwt";
    public const int MinimumSigningKeyBytes = 32;

    public string Issuer { get; set; } = "SPC.API";
    public string Audience { get; set; } = "SPC";
    public string? SigningKey { get; set; }

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenIdleHours { get; set; } = 8;
    public int RefreshTokenAbsoluteDays { get; set; } = 7;
    public int RememberedDeviceDays { get; set; } = 30;
    public int TwoFactorChallengeMinutes { get; set; } = 5;
}

/// <summary>
/// Fails startup when the JWT settings are unusable (missing or short signing key, non-positive lifetimes).
/// </summary>
public class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add($"{JwtOptions.SectionName}:SigningKey is required (environment variable Security__Jwt__SigningKey).");
        }
        else if (Encoding.UTF8.GetByteCount(options.SigningKey) < JwtOptions.MinimumSigningKeyBytes)
        {
            failures.Add($"{JwtOptions.SectionName}:SigningKey must be at least {JwtOptions.MinimumSigningKeyBytes} bytes.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add($"{JwtOptions.SectionName}:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add($"{JwtOptions.SectionName}:Audience is required.");
        }

        if (options.AccessTokenMinutes <= 0 || options.RefreshTokenIdleHours <= 0 || options.RefreshTokenAbsoluteDays <= 0
            || options.RememberedDeviceDays <= 0 || options.TwoFactorChallengeMinutes <= 0)
        {
            failures.Add($"{JwtOptions.SectionName} lifetimes must be positive.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// Login rate limit (S7), bound from Security:RateLimit. Fixed window per client IP.
/// </summary>
public class LoginRateLimitOptions
{
    public const string SectionName = "Security:RateLimit";
    public const string PolicyName = "auth-login";

    public int LoginPermitLimit { get; set; } = 10;
    public int LoginWindowSeconds { get; set; } = 60;
}
