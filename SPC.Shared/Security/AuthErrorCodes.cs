namespace SPC.Shared.Security;

/// <summary>
/// Stable machine codes of the auth and users API errors. The API keeps its Spanish <c>error</c> text for backward
/// compatibility and adds one of these as <c>code</c> (or a parallel <c>codes</c> list next to <c>errors</c>), so
/// clients can translate by code. Codes never change once released; the Web maps each one to a resource key.
/// </summary>
public static class AuthErrorCodes
{
    // Sign-in and session.
    public const string InvalidCredentials = "auth.invalid_credentials";
    public const string LockedOut = "auth.locked_out";
    public const string InvalidTwoFactorChallenge = "auth.invalid_two_factor_challenge";
    public const string InvalidTwoFactorCode = "auth.invalid_two_factor_code";
    public const string InvalidRecoveryCode = "auth.invalid_recovery_code";
    public const string InvalidRefreshToken = "auth.invalid_refresh_token";
    public const string MustChangePassword = "auth.must_change_password";
    public const string PasswordChangeFailed = "auth.password_change_failed";
    public const string InvalidPassword = "auth.invalid_password";
    public const string LanguageUnsupported = "auth.language_unsupported";

    // Two-factor management.
    public const string TwoFactorAlreadyEnabled = "auth.two_factor_already_enabled";
    public const string TwoFactorNotEnabled = "auth.two_factor_not_enabled";
    public const string TwoFactorSetupRequired = "auth.two_factor_setup_required";
    public const string TwoFactorConfirmationRequired = "auth.two_factor_confirmation_required";

    // Identity errors (items of the <c>codes</c> list).
    public const string PasswordMismatch = "auth.password_mismatch";
    public const string PasswordTooShort = "auth.password_too_short";
    public const string PasswordRequiresUpper = "auth.password_requires_upper";
    public const string PasswordRequiresLower = "auth.password_requires_lower";
    public const string PasswordRequiresDigit = "auth.password_requires_digit";
    public const string PasswordRequiresNonAlphanumeric = "auth.password_requires_non_alphanumeric";
    public const string PasswordRequiresUniqueChars = "auth.password_requires_unique_chars";
    public const string InvalidEmail = "auth.invalid_email";
    public const string DuplicateEmail = "auth.duplicate_email";
    public const string ConcurrencyFailure = "auth.concurrency_failure";

    /// <summary>
    /// Anything the API has no specific code for (also the Web fallback for a missing code).
    /// </summary>
    public const string Unknown = "auth.unknown_error";

    // Web-only conditions (no usable API body): API unreachable, rate limited, expired 2FA challenge cookie, unexpected
    // answer, expired session, forbidden.
    public const string Unavailable = "auth.unavailable";
    public const string TooManyAttempts = "auth.too_many_attempts";
    public const string ChallengeExpired = "auth.challenge_expired";
    public const string Unexpected = "auth.unexpected_error";
    public const string SessionExpired = "auth.session_expired";
    public const string Forbidden = "auth.forbidden";

    // Users management.
    public const string UserNotFound = "users.not_found";
    public const string InvalidRole = "users.invalid_role";
    public const string DuplicateUserName = "users.duplicate_user_name";
    public const string InvalidUserName = "users.invalid_user_name";
    public const string SalesRepNotFound = "users.sales_rep_not_found";
    public const string UserNameRequired = "users.user_name_required";
    public const string DisplayNameRequired = "users.display_name_required";
    public const string PasswordPolicy = "users.password_policy";
    public const string CreateFailed = "users.create_failed";
    public const string UpdateFailed = "users.update_failed";
    public const string LastActiveAdmin = "users.last_admin";
    public const string CannotDisableSelf = "users.cannot_disable_self";
    public const string CannotDemoteSelf = "users.cannot_demote_self";

    /// <summary>
    /// Every code, for documentation and consistency tests.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = typeof(AuthErrorCodes)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(field => field.IsLiteral && field.FieldType == typeof(string))
        .Select(field => (string)field.GetRawConstantValue()!)
        .ToList();
}
