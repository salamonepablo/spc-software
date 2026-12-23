using Microsoft.AspNetCore.Identity;
using SPC.API.Contracts.Auth;
using SPC.API.Data.Identity;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

public sealed record TwoFactorResult<T>(T? Value, string? Error = null, bool UserNotFound = false, string? Code = null)
{
    public bool Succeeded => Error is null && !UserNotFound;

    public static TwoFactorResult<T> Fail(string error, string code) => new(default, error, Code: code);

    public static TwoFactorResult<T> NotFound() => new(default, null, UserNotFound: true);
}

public interface ITwoFactorManagementService
{
    /// <summary>
    /// Generates a new authenticator key (QR data) while 2FA is still disabled.
    /// </summary>
    Task<TwoFactorResult<TwoFactorSetupResponse>> BeginSetupAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables 2FA after the user proves the authenticator works; returns the recovery codes.
    /// </summary>
    Task<TwoFactorResult<RecoveryCodesResponse>> EnableAsync(string userId, string? code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Disables 2FA with the current code or the password, discards the key and revokes remembered devices.
    /// </summary>
    Task<TwoFactorResult<bool>> DisableAsync(string userId, DisableTwoFactorRequest request, CancellationToken cancellationToken = default);

    Task<TwoFactorResult<RecoveryCodesResponse>> RegenerateRecoveryCodesAsync(string userId, string? code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Admin reset (S3): disables 2FA without confirmation, discards the key and revokes remembered devices.
    /// </summary>
    Task<TwoFactorResult<bool>> ResetAsync(string userId, CancellationToken cancellationToken = default);
}

public class TwoFactorManagementService : ITwoFactorManagementService
{
    public const int RecoveryCodeCount = 10;
    private const string Issuer = "SPC";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRememberedDeviceStore _devices;

    public TwoFactorManagementService(UserManager<ApplicationUser> userManager, IRememberedDeviceStore devices)
    {
        _userManager = userManager;
        _devices = devices;
    }

    public async Task<TwoFactorResult<TwoFactorSetupResponse>> BeginSetupAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await FindActiveAsync(userId);
        if (user is null)
        {
            return TwoFactorResult<TwoFactorSetupResponse>.NotFound();
        }

        if (await _userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorResult<TwoFactorSetupResponse>.Fail(AuthMessages.TwoFactorAlreadyEnabled, AuthErrorCodes.TwoFactorAlreadyEnabled);
        }

        await _userManager.ResetAuthenticatorKeyAsync(user);
        var key = await _userManager.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        var uri = $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(user.UserName ?? string.Empty)}" +
                  $"?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";
        return new TwoFactorResult<TwoFactorSetupResponse>(new TwoFactorSetupResponse(key, uri));
    }

    public async Task<TwoFactorResult<RecoveryCodesResponse>> EnableAsync(string userId, string? code, CancellationToken cancellationToken = default)
    {
        var user = await FindActiveAsync(userId);
        if (user is null)
        {
            return TwoFactorResult<RecoveryCodesResponse>.NotFound();
        }

        if (await _userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorResult<RecoveryCodesResponse>.Fail(AuthMessages.TwoFactorAlreadyEnabled, AuthErrorCodes.TwoFactorAlreadyEnabled);
        }

        if (string.IsNullOrEmpty(await _userManager.GetAuthenticatorKeyAsync(user)))
        {
            return TwoFactorResult<RecoveryCodesResponse>.Fail(AuthMessages.TwoFactorSetupRequired, AuthErrorCodes.TwoFactorSetupRequired);
        }

        if (!await VerifyCodeAsync(user, code))
        {
            return TwoFactorResult<RecoveryCodesResponse>.Fail(AuthMessages.InvalidTwoFactorCode, AuthErrorCodes.InvalidTwoFactorCode);
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        return new TwoFactorResult<RecoveryCodesResponse>(await GenerateRecoveryCodesAsync(user));
    }

    public async Task<TwoFactorResult<bool>> DisableAsync(string userId, DisableTwoFactorRequest request, CancellationToken cancellationToken = default)
    {
        var user = await FindActiveAsync(userId);
        if (user is null)
        {
            return TwoFactorResult<bool>.NotFound();
        }

        if (!await _userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorResult<bool>.Fail(AuthMessages.TwoFactorNotEnabled, AuthErrorCodes.TwoFactorNotEnabled);
        }

        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            if (!await VerifyCodeAsync(user, request.Code))
            {
                return TwoFactorResult<bool>.Fail(AuthMessages.InvalidTwoFactorCode, AuthErrorCodes.InvalidTwoFactorCode);
            }
        }
        else if (!string.IsNullOrEmpty(request.Password))
        {
            if (!await _userManager.CheckPasswordAsync(user, request.Password))
            {
                return TwoFactorResult<bool>.Fail(AuthMessages.InvalidPassword, AuthErrorCodes.InvalidPassword);
            }
        }
        else
        {
            return TwoFactorResult<bool>.Fail(AuthMessages.TwoFactorConfirmationRequired, AuthErrorCodes.TwoFactorConfirmationRequired);
        }

        await TurnOffAsync(user, cancellationToken);
        return new TwoFactorResult<bool>(true);
    }

    public async Task<TwoFactorResult<RecoveryCodesResponse>> RegenerateRecoveryCodesAsync(
        string userId, string? code, CancellationToken cancellationToken = default)
    {
        var user = await FindActiveAsync(userId);
        if (user is null)
        {
            return TwoFactorResult<RecoveryCodesResponse>.NotFound();
        }

        if (!await _userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorResult<RecoveryCodesResponse>.Fail(AuthMessages.TwoFactorNotEnabled, AuthErrorCodes.TwoFactorNotEnabled);
        }

        if (!await VerifyCodeAsync(user, code))
        {
            return TwoFactorResult<RecoveryCodesResponse>.Fail(AuthMessages.InvalidTwoFactorCode, AuthErrorCodes.InvalidTwoFactorCode);
        }

        return new TwoFactorResult<RecoveryCodesResponse>(await GenerateRecoveryCodesAsync(user));
    }

    public async Task<TwoFactorResult<bool>> ResetAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return TwoFactorResult<bool>.NotFound();
        }

        await TurnOffAsync(user, cancellationToken);
        return new TwoFactorResult<bool>(true);
    }

    private async Task TurnOffAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        await _devices.RevokeAllForUserAsync(user.Id, cancellationToken);
    }

    private async Task<ApplicationUser?> FindActiveAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        return user is { IsActive: true } ? user : null;
    }

    private Task<bool> VerifyCodeAsync(ApplicationUser user, string? code) =>
        _userManager.VerifyTwoFactorTokenAsync(
            user, _userManager.Options.Tokens.AuthenticatorTokenProvider, AuthService.NormalizeCode(code));

    private async Task<RecoveryCodesResponse> GenerateRecoveryCodesAsync(ApplicationUser user) =>
        new((await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))?.ToList() ?? []);
}
