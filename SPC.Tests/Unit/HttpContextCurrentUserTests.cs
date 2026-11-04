using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using SPC.API.Services.Security;
using SPC.Shared.Security;

namespace SPC.Tests.Unit;

/// <summary>
/// Acting user resolved from the authenticated principal's claims (S6).
/// </summary>
public sealed class HttpContextCurrentUserTests
{
    [Fact]
    public void AuthenticatedUser_MapsSubAndNameClaims()
    {
        var user = CreateUser(new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(SpcClaimTypes.UserId, "user-42"),
            new Claim(SpcClaimTypes.UserName, "ana.ventas"),
            new Claim(SpcClaimTypes.DisplayName, "Ana Ventas"),
            new Claim(SpcClaimTypes.Role, Roles.Ventas)
        ], "Bearer", SpcClaimTypes.UserName, SpcClaimTypes.Role)));

        user.UserId.Should().Be("user-42");
        user.UserName.Should().Be("ana.ventas");
    }

    [Fact]
    public void AnonymousPrincipal_ReturnsNulls_EvenWithClaims()
    {
        var user = CreateUser(new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(SpcClaimTypes.UserId, "user-42"),
            new Claim(SpcClaimTypes.UserName, "ana.ventas")
        ])));

        user.UserId.Should().BeNull();
        user.UserName.Should().BeNull();
    }

    [Fact]
    public void NoHttpContext_ReturnsNulls()
    {
        var user = new HttpContextCurrentUser(new HttpContextAccessor());

        user.UserId.Should().BeNull();
        user.UserName.Should().BeNull();
    }

    [Fact]
    public void AuthenticatedUser_WithoutClaimsOrBlankValues_ReturnsNulls()
    {
        var user = CreateUser(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(SpcClaimTypes.UserName, "  ")], "Bearer")));

        user.UserId.Should().BeNull();
        user.UserName.Should().BeNull();
    }

    [Fact]
    public void AnonymousCurrentUser_ReturnsNulls()
    {
        AnonymousCurrentUser.Instance.UserId.Should().BeNull();
        AnonymousCurrentUser.Instance.UserName.Should().BeNull();
    }

    private static HttpContextCurrentUser CreateUser(ClaimsPrincipal principal) =>
        new(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } });
}
