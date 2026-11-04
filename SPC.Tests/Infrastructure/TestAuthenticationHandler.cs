using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SPC.Shared.Security;

namespace SPC.Tests.Infrastructure;

/// <summary>
/// Test-only authentication. Requests without a bearer token are authenticated from headers so business tests
/// run as Admin by default; requests with a bearer token and every /api/auth request use the real JWT scheme.
/// </summary>
public class TestAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    public const string SelectorSchemeName = "TestOrJwt";

    /// <summary>Role of the test user (default Admin).</summary>
    public const string RoleHeader = "X-Test-Role";

    /// <summary>"true" sends the request with no identity.</summary>
    public const string AnonymousHeader = "X-Test-Anonymous";

    /// <summary>"true" adds the must_change_password claim.</summary>
    public const string MustChangePasswordHeader = "X-Test-MustChangePassword";

    /// <summary>Optional user id of the test user (default <see cref="TestUserId"/>).</summary>
    public const string UserIdHeader = "X-Test-UserId";

    /// <summary>Optional user name of the test user (default "test.{role}").</summary>
    public const string UserNameHeader = "X-Test-UserName";

    public const string TestUserId = "test-user-id";

    /// <summary>
    /// Forwards to JWT when the request carries a bearer token or targets /api/auth, otherwise to the test scheme.
    /// </summary>
    public static string SelectScheme(HttpContext context)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments("/api/auth"))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        return SchemeName;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (IsTrue(Request.Headers[AnonymousHeader]))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var role = Request.Headers[RoleHeader].ToString();
        if (string.IsNullOrWhiteSpace(role))
        {
            role = Roles.Admin;
        }

        var userId = Request.Headers[UserIdHeader].ToString();
        var userName = Request.Headers[UserNameHeader].ToString();
        var claims = new List<Claim>
        {
            new(SpcClaimTypes.UserId, string.IsNullOrWhiteSpace(userId) ? TestUserId : userId),
            new(SpcClaimTypes.UserName, string.IsNullOrWhiteSpace(userName) ? $"test.{role.ToLowerInvariant()}" : userName),
            new(SpcClaimTypes.Role, role)
        };
        if (IsTrue(Request.Headers[MustChangePasswordHeader]))
        {
            claims.Add(new Claim(SpcClaimTypes.MustChangePassword, "true"));
        }

        var identity = new ClaimsIdentity(claims, SchemeName, SpcClaimTypes.UserName, SpcClaimTypes.Role);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    private static bool IsTrue(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}
