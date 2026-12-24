using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using SPC.API.Contracts.Users;
using SPC.API.Data.Identity;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

/// <summary>
/// User-facing (Spanish) messages of the user management endpoints.
/// </summary>
public static class UserManagementMessages
{
    public const string UserNotFound = "Usuario no encontrado";
    public const string InvalidRole = "Rol inválido";
    public const string DuplicateUserName = "El usuario ya existe";
    public const string SalesRepNotFound = "Vendedor no encontrado";
    public const string UserNameRequired = "El nombre de usuario es obligatorio";
    public const string DisplayNameRequired = "El nombre para mostrar es obligatorio";
    public const string PasswordPolicy = "La contraseña no cumple la política";
    public const string CreateFailed = "No se pudo crear el usuario";
    public const string UpdateFailed = "No se pudo actualizar el usuario";
    public const string LastActiveAdmin = "Debe quedar al menos un administrador activo";
    public const string CannotDisableSelf = "No puede desactivar su propio usuario";
    public const string CannotDemoteSelf = "No puede quitarse el rol de administrador";
}

public enum UserManagementStatus
{
    Succeeded,
    NotFound,
    Invalid
}

public sealed record UserManagementResult(
    UserManagementStatus Status,
    UserResponse? User = null,
    string? Error = null,
    string? Code = null,
    IReadOnlyList<ErrorDetail>? Details = null)
{
    /// <summary>The texts of <see cref="Details"/>: derived, so the two lists can never disagree.</summary>
    public IReadOnlyList<string>? Errors => Details?.Select(detail => detail.Text).ToList();

    public static UserManagementResult Ok(UserResponse user) => new(UserManagementStatus.Succeeded, user);

    public static UserManagementResult NotFound() =>
        new(UserManagementStatus.NotFound, Error: UserManagementMessages.UserNotFound, Code: AuthErrorCodes.UserNotFound);

    public static UserManagementResult Invalid(string error, string code, IReadOnlyList<ErrorDetail>? details = null) =>
        new(UserManagementStatus.Invalid, Error: error, Code: code, Details: details);
}

/// <summary>
/// Admin user management (S3, S4). Every change that alters what a user may do revokes the user's refresh tokens,
/// so it takes effect at the next login (access tokens expire within 15 minutes).
/// </summary>
public interface IUserManagementService
{
    Task<IReadOnlyList<UserResponse>> ListAsync(CancellationToken cancellationToken = default);

    Task<UserResponse?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a user with exactly one role; the user must change the initial password on first login.
    /// </summary>
    Task<UserManagementResult> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates display name, role and sales rep. <paramref name="actorId"/> cannot remove its own Admin role.
    /// </summary>
    Task<UserManagementResult> UpdateAsync(string actorId, string id, UpdateUserRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deactivates the user and revokes refresh tokens and remembered devices. <paramref name="actorId"/> cannot disable itself.
    /// </summary>
    Task<UserManagementResult> DisableAsync(string actorId, string id, CancellationToken cancellationToken = default);

    Task<UserManagementResult> EnableAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a new password, forces a change on next login, clears lockout and revokes refresh tokens.
    /// </summary>
    Task<UserManagementResult> ResetPasswordAsync(string id, ResetPasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns off 2FA (key and remembered devices discarded) and revokes refresh tokens.
    /// </summary>
    Task<UserManagementResult> ResetTwoFactorAsync(string id, CancellationToken cancellationToken = default);

    Task<UserManagementResult> UnlockAsync(string id, CancellationToken cancellationToken = default);
}

public class UserManagementService : IUserManagementService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRefreshTokenStore _refreshTokens;
    private readonly IRememberedDeviceStore _devices;
    private readonly ITwoFactorManagementService _twoFactor;
    private readonly ISalesRepLookup _salesReps;
    private readonly TimeProvider _time;
    private readonly ILogger<UserManagementService> _logger;

    public UserManagementService(
        UserManager<ApplicationUser> userManager,
        IRefreshTokenStore refreshTokens,
        IRememberedDeviceStore devices,
        ITwoFactorManagementService twoFactor,
        ISalesRepLookup salesReps,
        TimeProvider time,
        ILogger<UserManagementService> logger)
    {
        _userManager = userManager;
        _refreshTokens = refreshTokens;
        _devices = devices;
        _twoFactor = twoFactor;
        _salesReps = salesReps;
        _time = time;
        _logger = logger;
    }

    public async Task<IReadOnlyList<UserResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var users = _userManager.Users.OrderBy(u => u.UserName).ToList();
        var result = new List<UserResponse>(users.Count);
        foreach (var user in users)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(await ToResponseAsync(user));
        }
        return result;
    }

    public async Task<UserResponse?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        return user is null ? null : await ToResponseAsync(user);
    }

    public async Task<UserManagementResult> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var userName = request.UserName?.Trim() ?? string.Empty;
        if (userName.Length == 0)
        {
            return UserManagementResult.Invalid(UserManagementMessages.UserNameRequired, AuthErrorCodes.UserNameRequired);
        }

        var invalid = await ValidateProfileAsync(request.DisplayName, request.Role, request.SalesRepId, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        if (await _userManager.FindByNameAsync(userName) is not null)
        {
            return UserManagementResult.Invalid(UserManagementMessages.DuplicateUserName, AuthErrorCodes.DuplicateUserName);
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            DisplayName = request.DisplayName.Trim(),
            SalesRepId = request.SalesRepId,
            MustChangePassword = true,
            IsActive = true,
            CreatedAtUtc = UtcNow
        };

        var passwordErrors = await ValidatePasswordAsync(user, request.InitialPassword);
        if (passwordErrors is not null)
        {
            return passwordErrors;
        }

        var created = await _userManager.CreateAsync(user, request.InitialPassword);
        if (!created.Succeeded)
        {
            return UserManagementResult.Invalid(UserManagementMessages.CreateFailed, AuthErrorCodes.CreateFailed, Describe(created));
        }

        var roleAdded = await _userManager.AddToRoleAsync(user, request.Role);
        if (!roleAdded.Succeeded)
        {
            // No transaction across Identity calls: undo the account so a failed create leaves nothing behind.
            await _userManager.DeleteAsync(user);
            return UserManagementResult.Invalid(UserManagementMessages.CreateFailed, AuthErrorCodes.CreateFailed, Describe(roleAdded));
        }

        return UserManagementResult.Ok(await ToResponseAsync(user));
    }

    public async Task<UserManagementResult> UpdateAsync(
        string actorId, string id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return UserManagementResult.NotFound();
        }

        var invalid = await ValidateProfileAsync(request.DisplayName, request.Role, request.SalesRepId, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        var roleChanged = currentRoles.Count != 1 || currentRoles[0] != request.Role;
        if (roleChanged && currentRoles.Contains(Roles.Admin) && request.Role != Roles.Admin)
        {
            if (user.Id == actorId)
            {
                return UserManagementResult.Invalid(UserManagementMessages.CannotDemoteSelf, AuthErrorCodes.CannotDemoteSelf);
            }

            if (user.IsActive && !await HasOtherActiveAdminAsync(user.Id))
            {
                return UserManagementResult.Invalid(UserManagementMessages.LastActiveAdmin, AuthErrorCodes.LastActiveAdmin);
            }
        }

        user.DisplayName = request.DisplayName.Trim();
        user.SalesRepId = request.SalesRepId;
        var updated = await _userManager.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return UserManagementResult.Invalid(UserManagementMessages.UpdateFailed, AuthErrorCodes.UpdateFailed, Describe(updated));
        }

        if (roleChanged)
        {
            if (currentRoles.Count > 0)
            {
                await _userManager.RemoveFromRolesAsync(user, currentRoles);
            }
            await _userManager.AddToRoleAsync(user, request.Role);
            await _refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken);
        }

        return UserManagementResult.Ok(await ToResponseAsync(user));
    }

    public async Task<UserManagementResult> DisableAsync(string actorId, string id, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return UserManagementResult.NotFound();
        }

        if (user.Id == actorId)
        {
            return UserManagementResult.Invalid(UserManagementMessages.CannotDisableSelf, AuthErrorCodes.CannotDisableSelf);
        }

        if (user.IsActive && await _userManager.IsInRoleAsync(user, Roles.Admin) && !await HasOtherActiveAdminAsync(user.Id))
        {
            return UserManagementResult.Invalid(UserManagementMessages.LastActiveAdmin, AuthErrorCodes.LastActiveAdmin);
        }

        if (user.IsActive)
        {
            user.IsActive = false;
            await _userManager.UpdateAsync(user);
        }

        await _refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken);
        await _devices.RevokeAllForUserAsync(user.Id, cancellationToken);
        return UserManagementResult.Ok(await ToResponseAsync(user));
    }

    public async Task<UserManagementResult> EnableAsync(string id, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return UserManagementResult.NotFound();
        }

        if (!user.IsActive)
        {
            user.IsActive = true;
            await _userManager.UpdateAsync(user);
        }

        return UserManagementResult.Ok(await ToResponseAsync(user));
    }

    public async Task<UserManagementResult> ResetPasswordAsync(
        string id, ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return UserManagementResult.NotFound();
        }

        var passwordErrors = await ValidatePasswordAsync(user, request.NewPassword);
        if (passwordErrors is not null)
        {
            return passwordErrors;
        }

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var reset = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!reset.Succeeded)
        {
            return UserManagementResult.Invalid(UserManagementMessages.PasswordPolicy, AuthErrorCodes.PasswordPolicy, Describe(reset));
        }

        user.MustChangePassword = true;
        await _userManager.UpdateAsync(user);
        await ClearLockoutAsync(user);
        await _refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken);
        return UserManagementResult.Ok(await ToResponseAsync(user));
    }

    public async Task<UserManagementResult> ResetTwoFactorAsync(string id, CancellationToken cancellationToken = default)
    {
        var reset = await _twoFactor.ResetAsync(id, cancellationToken);
        if (reset.UserNotFound)
        {
            return UserManagementResult.NotFound();
        }

        await _refreshTokens.RevokeAllForUserAsync(id, cancellationToken);
        var user = await _userManager.FindByIdAsync(id);
        return user is null ? UserManagementResult.NotFound() : UserManagementResult.Ok(await ToResponseAsync(user));
    }

    public async Task<UserManagementResult> UnlockAsync(string id, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return UserManagementResult.NotFound();
        }

        await ClearLockoutAsync(user);
        return UserManagementResult.Ok(await ToResponseAsync(user));
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    private async Task<UserManagementResult?> ValidateProfileAsync(
        string? displayName, string? role, int? salesRepId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return UserManagementResult.Invalid(UserManagementMessages.DisplayNameRequired, AuthErrorCodes.DisplayNameRequired);
        }

        if (role is null || !Roles.All.Contains(role, StringComparer.Ordinal))
        {
            return UserManagementResult.Invalid(UserManagementMessages.InvalidRole, AuthErrorCodes.InvalidRole);
        }

        if (salesRepId is { } salesRep && !await _salesReps.IsActiveAsync(salesRep, cancellationToken))
        {
            return UserManagementResult.Invalid(UserManagementMessages.SalesRepNotFound, AuthErrorCodes.SalesRepNotFound);
        }

        return null;
    }

    /// <summary>
    /// Runs the configured password validators before anything is stored, so a weak password changes nothing.
    /// </summary>
    private async Task<UserManagementResult?> ValidatePasswordAsync(ApplicationUser user, string? password)
    {
        var errors = new List<IdentityError>();
        foreach (var validator in _userManager.PasswordValidators)
        {
            var result = await validator.ValidateAsync(_userManager, user, password ?? string.Empty);
            errors.AddRange(result.Errors);
        }

        return errors.Count == 0
            ? null
            : UserManagementResult.Invalid(
                UserManagementMessages.PasswordPolicy, AuthErrorCodes.PasswordPolicy, AuthMessages.Describe(errors, _userManager.Options, _logger));
    }

    private async Task<bool> HasOtherActiveAdminAsync(string userId) =>
        (await _userManager.GetUsersInRoleAsync(Roles.Admin)).Any(u => u.IsActive && u.Id != userId);

    private async Task ClearLockoutAsync(ApplicationUser user)
    {
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
    }

    private IReadOnlyList<ErrorDetail> Describe(IdentityResult result) =>
        AuthMessages.Describe(result.Errors, _userManager.Options, _logger);

    private async Task<UserResponse> ToResponseAsync(ApplicationUser user)
    {
        var roles = (await _userManager.GetRolesAsync(user)).OrderBy(role => role, StringComparer.Ordinal).ToList();
        var lockoutEnd = user.LockoutEnd is { } end && end.UtcDateTime > UtcNow ? end.UtcDateTime : (DateTime?)null;
        return new UserResponse(
            user.Id,
            user.UserName ?? string.Empty,
            user.DisplayName,
            roles,
            user.IsActive,
            user.TwoFactorEnabled,
            user.MustChangePassword,
            lockoutEnd,
            user.SalesRepId,
            user.CreatedAtUtc);
    }
}
