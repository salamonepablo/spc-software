namespace SPC.Shared.Security;

/// <summary>
/// The user acting on the current request. Values are null when no user is authenticated (background work,
/// legacy callers), so audit fields stay null instead of guessing.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Identity user id (claim <see cref="SpcClaimTypes.UserId"/>).</summary>
    string? UserId { get; }

    /// <summary>Login user name (claim <see cref="SpcClaimTypes.UserName"/>).</summary>
    string? UserName { get; }
}

/// <summary>
/// No acting user: every value is null.
/// </summary>
public sealed class AnonymousCurrentUser : ICurrentUser
{
    public static readonly AnonymousCurrentUser Instance = new();

    private AnonymousCurrentUser()
    {
    }

    public string? UserId => null;

    public string? UserName => null;
}
