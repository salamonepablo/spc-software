namespace SPC.API.Contracts.Users;

/// <summary>
/// New account created by an Admin. The user must change <see cref="InitialPassword"/> on first login.
/// </summary>
public sealed record CreateUserRequest(
    string UserName,
    string DisplayName,
    string Role,
    string InitialPassword,
    int? SalesRepId = null);

/// <summary>
/// Replaces display name, the single role and the sales rep link (null clears it).
/// </summary>
public sealed record UpdateUserRequest(string DisplayName, string Role, int? SalesRepId = null);

public sealed record ResetPasswordRequest(string NewPassword);

public sealed record UserResponse(
    string Id,
    string UserName,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool TwoFactorEnabled,
    bool MustChangePassword,
    DateTime? LockedOutUntilUtc,
    int? SalesRepId,
    DateTime CreatedAtUtc);
