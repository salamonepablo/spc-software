namespace SPC.Web.Security;

/// <summary>
/// API tokens of one Web session. Kept only on the server (<see cref="IUserTokenStore"/>), never in the cookie.
/// </summary>
public sealed record UserSessionTokens(string AccessToken, DateTime AccessTokenExpiresAtUtc, string RefreshToken);
