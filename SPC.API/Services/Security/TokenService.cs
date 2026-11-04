using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SPC.API.Data.Identity;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

public interface ITokenService
{
    /// <summary>
    /// Issues a signed JWT access token for the user (S5, 15 minutes by default).
    /// </summary>
    AccessToken CreateAccessToken(ApplicationUser user, IReadOnlyCollection<string> roles);
}

public class TokenService : ITokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _time;
    private readonly JsonWebTokenHandler _handler = new();

    public TokenService(IOptions<JwtOptions> options, TimeProvider time)
    {
        _options = options.Value;
        _time = time;
    }

    public AccessToken CreateAccessToken(ApplicationUser user, IReadOnlyCollection<string> roles)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(SpcClaimTypes.UserId, user.Id),
            new(SpcClaimTypes.UserName, user.UserName ?? string.Empty),
            new(SpcClaimTypes.DisplayName, user.DisplayName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        claims.AddRange(roles.Select(role => new Claim(SpcClaimTypes.Role, role)));
        if (user.MustChangePassword)
        {
            claims.Add(new Claim(SpcClaimTypes.MustChangePassword, "true"));
        }

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(CreateSigningKey(_options), SecurityAlgorithms.HmacSha256)
        });

        return new AccessToken(token, expires);
    }

    internal static SymmetricSecurityKey CreateSigningKey(JwtOptions options) =>
        new(Encoding.UTF8.GetBytes(options.SigningKey!));
}
