using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Identity;
using SPC.API.Contracts.Auth;
using SPC.API.Data.Identity;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

public enum AuthFailure
{
    InvalidCredentials,
    LockedOut,
    InvalidTwoFactorChallenge,
    InvalidTwoFactorCode,
    InvalidRecoveryCode,
    InvalidRefreshToken
}

/// <summary>
/// Outcome of a sign-in step: tokens, a 2FA challenge, or a failure.
/// </summary>
public sealed record AuthResult(
    AuthTokensResponse? Tokens = null,
    TwoFactorRequiredResponse? TwoFactor = null,
    AuthFailure? Failure = null)
{
    public static AuthResult Fail(AuthFailure failure) => new(Failure: failure);
}

public sealed record PasswordChangeResult(
    AuthTokensResponse? Tokens,
    IReadOnlyList<string> Errors,
    bool UserNotFound = false,
    IReadOnlyList<ErrorDetail>? Details = null)
{
    public bool Succeeded => Tokens is not null;
}

public interface IAuthService
{
    Task<AuthResult> LoginAsync(LoginRequest request, string? clientIp, CancellationToken cancellationToken = default);

    Task<AuthResult> LoginWithTwoFactorAsync(TwoFactorLoginRequest request, string? clientIp, CancellationToken cancellationToken = default);

    Task<AuthResult> LoginWithRecoveryCodeAsync(RecoveryCodeLoginRequest request, string? clientIp, CancellationToken cancellationToken = default);

    Task<AuthResult> RefreshAsync(string? refreshToken, string? clientIp, CancellationToken cancellationToken = default);

    Task LogoutAsync(string userId, string? refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the password, clears MustChangePassword, revokes every refresh token of the user and starts a new session.
    /// </summary>
    Task<PasswordChangeResult> ChangePasswordAsync(string userId, ChangePasswordRequest request, string? clientIp, CancellationToken cancellationToken = default);

    Task<CurrentUserResponse?> GetCurrentUserAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the preferred UI language of the user; null or blank clears it. Unsupported values change nothing.
    /// </summary>
    Task<LanguageChangeResult> SetPreferredLanguageAsync(string userId, string? language, CancellationToken cancellationToken = default);
}

public enum LanguageChangeResult
{
    Changed,
    UserNotFound,
    Unsupported
}

/// <summary>
/// Sign-in orchestration (S2, S3, S5). Uses UserManager checks directly (no SignInManager/cookies) so lockout counts
/// apply to the password and the second-factor steps.
/// </summary>
public class AuthService : IAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ITokenService _tokens;
    private readonly IRefreshTokenStore _refreshTokens;
    private readonly IRememberedDeviceStore _devices;
    private readonly ITwoFactorChallengeStore _challenges;
    private readonly ILogger<AuthService> _logger;

    // Hash of a random secret, computed once with the configured hasher, used to spend comparable hashing work
    // when the user does not exist or is inactive (S2: login must not reveal account existence).
    private static string? s_dummyPasswordHash;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        ITokenService tokens,
        IRefreshTokenStore refreshTokens,
        IRememberedDeviceStore devices,
        ITwoFactorChallengeStore challenges,
        ILogger<AuthService>? logger = null)
    {
        _userManager = userManager;
        _tokens = tokens;
        _refreshTokens = refreshTokens;
        _devices = devices;
        _challenges = challenges;
        _logger = logger ?? NullLogger<AuthService>.Instance;
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, string? clientIp, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
        {
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        // Unknown, inactive, locked and wrong-password attempts all answer InvalidCredentials after one password
        // hash verification, so neither the response nor the work done reveals whether the account exists or is locked.
        var user = await _userManager.FindByNameAsync(request.UserName.Trim());
        if (user is null || !user.IsActive)
        {
            VerifyDummyPassword(request.Password);
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            // Even the correct password issues nothing while locked; the attempt does not extend the lockout.
            await _userManager.CheckPasswordAsync(user, request.Password);
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        if (!await _userManager.CheckPasswordAsync(user, request.Password))
        {
            // Counts toward lockout (S2: 5 attempts / 15 minutes); the attempt that locks still answers generically.
            await _userManager.AccessFailedAsync(user);
            return AuthResult.Fail(AuthFailure.InvalidCredentials);
        }

        if (await _userManager.GetTwoFactorEnabledAsync(user)
            && !await _devices.IsValidAsync(user.Id, request.DeviceToken, cancellationToken))
        {
            // The failed-attempt counter is reset only after the second factor succeeds.
            var challenge = await _challenges.CreateAsync(user.Id, cancellationToken);
            return new AuthResult(TwoFactor: new TwoFactorRequiredResponse(challenge));
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return new AuthResult(await IssueTokensAsync(user, clientIp, null, cancellationToken));
    }

    public Task<AuthResult> LoginWithTwoFactorAsync(TwoFactorLoginRequest request, string? clientIp, CancellationToken cancellationToken = default) =>
        CompleteSecondFactorAsync(
            request.TwoFactorToken,
            user => _userManager.VerifyTwoFactorTokenAsync(
                user, _userManager.Options.Tokens.AuthenticatorTokenProvider, NormalizeCode(request.Code)),
            AuthFailure.InvalidTwoFactorCode,
            request.RememberDevice,
            clientIp,
            cancellationToken);

    public Task<AuthResult> LoginWithRecoveryCodeAsync(RecoveryCodeLoginRequest request, string? clientIp, CancellationToken cancellationToken = default) =>
        CompleteSecondFactorAsync(
            request.TwoFactorToken,
            async user => (await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                user, (request.RecoveryCode ?? string.Empty).Replace(" ", string.Empty))).Succeeded,
            AuthFailure.InvalidRecoveryCode,
            rememberDevice: false,
            clientIp,
            cancellationToken);

    public async Task<AuthResult> RefreshAsync(string? refreshToken, string? clientIp, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return AuthResult.Fail(AuthFailure.InvalidRefreshToken);
        }

        var rotation = await _refreshTokens.RotateAsync(refreshToken, clientIp, cancellationToken);
        if (rotation.Status != RefreshTokenStatus.Rotated)
        {
            return AuthResult.Fail(AuthFailure.InvalidRefreshToken);
        }

        var user = await _userManager.FindByIdAsync(rotation.UserId!);
        if (user is null || !user.IsActive)
        {
            await _refreshTokens.RevokeAllForUserAsync(rotation.UserId!, cancellationToken);
            return AuthResult.Fail(AuthFailure.InvalidRefreshToken);
        }

        var roles = await GetRolesAsync(user);
        var access = _tokens.CreateAccessToken(user, roles);
        return new AuthResult(BuildResponse(user, roles, access, rotation.NewToken!, null));
    }

    public Task LogoutAsync(string userId, string? refreshToken, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(refreshToken)
            ? Task.CompletedTask
            : _refreshTokens.RevokeFamilyAsync(refreshToken, userId, cancellationToken);

    public async Task<PasswordChangeResult> ChangePasswordAsync(
        string userId, ChangePasswordRequest request, string? clientIp, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return new PasswordChangeResult(null, [], UserNotFound: true);
        }

        var changed = await _userManager.ChangePasswordAsync(user, request.CurrentPassword ?? string.Empty, request.NewPassword ?? string.Empty);
        if (!changed.Succeeded)
        {
            var details = AuthMessages.Describe(changed.Errors, _userManager.Options, _logger);
            return new PasswordChangeResult(null, details.Select(detail => detail.Text).ToList(), Details: details);
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _userManager.UpdateAsync(user);
        }

        await _refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken);
        return new PasswordChangeResult(await IssueTokensAsync(user, clientIp, null, cancellationToken), []);
    }

    public async Task<CurrentUserResponse?> GetCurrentUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return null;
        }

        return new CurrentUserResponse(
            user.Id,
            user.UserName ?? string.Empty,
            user.DisplayName,
            await GetRolesAsync(user),
            user.MustChangePassword,
            await _userManager.GetTwoFactorEnabledAsync(user),
            user.PreferredLanguage);
    }

    public async Task<LanguageChangeResult> SetPreferredLanguageAsync(string userId, string? language, CancellationToken cancellationToken = default)
    {
        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(language) && !SupportedLanguages.TryNormalize(language, out normalized))
        {
            return LanguageChangeResult.Unsupported;
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return LanguageChangeResult.UserNotFound;
        }

        user.PreferredLanguage = normalized;
        var update = await _userManager.UpdateAsync(user);
        return update.Succeeded ? LanguageChangeResult.Changed : LanguageChangeResult.UserNotFound;
    }

    private async Task<AuthResult> CompleteSecondFactorAsync(
        string? twoFactorToken,
        Func<ApplicationUser, Task<bool>> verify,
        AuthFailure wrongCodeFailure,
        bool rememberDevice,
        string? clientIp,
        CancellationToken cancellationToken)
    {
        var userId = await _challenges.FindActiveUserIdAsync(twoFactorToken, cancellationToken);
        if (userId is null)
        {
            return AuthResult.Fail(AuthFailure.InvalidTwoFactorChallenge);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return AuthResult.Fail(AuthFailure.InvalidTwoFactorChallenge);
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return AuthResult.Fail(AuthFailure.LockedOut);
        }

        if (!await verify(user))
        {
            return AuthResult.Fail(await RegisterFailureAsync(user, wrongCodeFailure));
        }

        await _challenges.ConsumeAsync(twoFactorToken!, cancellationToken);
        await _userManager.ResetAccessFailedCountAsync(user);

        var deviceToken = rememberDevice ? await _devices.CreateAsync(user.Id, cancellationToken) : null;
        return new AuthResult(await IssueTokensAsync(user, clientIp, deviceToken, cancellationToken));
    }

    private void VerifyDummyPassword(string password)
    {
        var hasher = _userManager.PasswordHasher;
        var probe = new ApplicationUser();
        var hash = s_dummyPasswordHash ??= hasher.HashPassword(probe, OpaqueToken.Create());
        hasher.VerifyHashedPassword(probe, hash, password);
    }

    private async Task<AuthFailure> RegisterFailureAsync(ApplicationUser user, AuthFailure failure)
    {
        await _userManager.AccessFailedAsync(user);
        return await _userManager.IsLockedOutAsync(user) ? AuthFailure.LockedOut : failure;
    }

    private async Task<AuthTokensResponse> IssueTokensAsync(
        ApplicationUser user, string? clientIp, string? deviceToken, CancellationToken cancellationToken)
    {
        var roles = await GetRolesAsync(user);
        var access = _tokens.CreateAccessToken(user, roles);
        var refresh = await _refreshTokens.IssueAsync(user.Id, clientIp, cancellationToken);
        return BuildResponse(user, roles, access, refresh, deviceToken);
    }

    private async Task<IReadOnlyList<string>> GetRolesAsync(ApplicationUser user) =>
        (await _userManager.GetRolesAsync(user)).OrderBy(role => role, StringComparer.Ordinal).ToList();

    private static AuthTokensResponse BuildResponse(
        ApplicationUser user, IReadOnlyList<string> roles, AccessToken access, string refreshToken, string? deviceToken) =>
        new(
            access.Token,
            access.ExpiresAtUtc,
            refreshToken,
            user.MustChangePassword,
            new AuthUserResponse(user.Id, user.UserName ?? string.Empty, user.DisplayName, roles, user.PreferredLanguage),
            deviceToken);

    internal static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);
}
