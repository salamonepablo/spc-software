extern alias SPCWEB;

using System.Net;
using System.Security.Claims;
using System.Text;
using FluentAssertions;
using SPC.Shared.Security;
using AuthApiClient = SPCWEB::SPC.Web.Services.Auth.AuthApiClient;
using LocalReturnUrl = SPCWEB::SPC.Web.Security.LocalReturnUrl;
using PrintRoutes = SPCWEB::SPC.Web.Security.PrintRoutes;
using SidebarMenu = SPCWEB::SPC.Web.Navigation.SidebarMenu;
using UserCapabilities = SPCWEB::SPC.Web.Security.UserCapabilities;

namespace SPC.Tests.Unit.WebSecurity;

/// <summary>
/// Return URL validation, role capabilities, print routes and auth client headers of the Web (S4, S5).
/// </summary>
public sealed class WebAuthorizationHelpersTests
{
    [Theory]
    [InlineData("/payments/12?branchId=3", "/payments/12?branchId=3")]
    [InlineData("/", "/")]
    [InlineData("/clientes", "/clientes")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("   ", "/")]
    [InlineData("https://evil.test/", "/")]
    [InlineData("http://localhost/clientes", "/")]
    [InlineData("//evil.test/path", "/")]
    [InlineData("/\\evil.test", "/")]
    [InlineData("\\\\evil.test", "/")]
    [InlineData("javascript:alert(1)", "/")]
    [InlineData("clientes", "/")]
    [InlineData("/%2F%2Fevil.test", "/%2F%2Fevil.test")]
    [InlineData("/\r\nSet-Cookie:x=1", "/")]
    public void ReturnUrl_OnlyLocalPathsAreKept(string? returnUrl, string expected)
    {
        LocalReturnUrl.Sanitize(returnUrl).Should().Be(expected);
    }

    [Theory]
    [InlineData(Roles.Admin, true, true)]
    [InlineData(Roles.Ventas, true, false)]
    [InlineData(Roles.Consulta, false, false)]
    public void Capabilities_FollowTheRole(string role, bool canWrite, bool canManageUsers)
    {
        var capabilities = UserCapabilities.From(User(role));

        capabilities.IsAuthenticated.Should().BeTrue();
        capabilities.CanWrite.Should().Be(canWrite);
        capabilities.CanManageUsers.Should().Be(canManageUsers);
        capabilities.DisplayName.Should().Be("Usuario Prueba");
    }

    [Fact]
    public void Capabilities_AnonymousOrUnknownRole_HasNoWriteOrAdminAccess()
    {
        var anonymous = UserCapabilities.From(new ClaimsPrincipal(new ClaimsIdentity()));
        var unknown = UserCapabilities.From(User("Otro"));

        anonymous.IsAuthenticated.Should().BeFalse();
        anonymous.CanWrite.Should().BeFalse();
        unknown.CanWrite.Should().BeFalse();
        unknown.CanManageUsers.Should().BeFalse();
    }

    [Fact]
    public void Capabilities_MustChangePassword_RemovesWriteAndAdminAccess()
    {
        var user = User(Roles.Admin);
        ((ClaimsIdentity)user.Identity!).AddClaim(new Claim(SpcClaimTypes.MustChangePassword, "true"));

        var capabilities = UserCapabilities.From(user);

        capabilities.MustChangePassword.Should().BeTrue();
        capabilities.CanWrite.Should().BeFalse();
        capabilities.CanManageUsers.Should().BeFalse();
    }

    [Fact]
    public void Sidebar_ConsultaSeesBranchesWithoutCreateChildren()
    {
        var branches = SidebarMenu.SalesBranchesFor(UserCapabilities.From(User(Roles.Consulta)));

        branches.Select(b => b.Title).Should().Equal(SidebarMenu.SalesBranches.Select(b => b.Title));
        branches.Should().OnlyContain(b => b.Children.Count == 0);
    }

    [Theory]
    [InlineData(Roles.Ventas)]
    [InlineData(Roles.Admin)]
    public void Sidebar_WritersSeeCreateChildren(string role)
    {
        var branches = SidebarMenu.SalesBranchesFor(UserCapabilities.From(User(role)));

        branches.Should().BeEquivalentTo(SidebarMenu.SalesBranches);
    }

    [Fact]
    public void PrintRoutes_AreRelativeWebRoutes()
    {
        PrintRoutes.DeliveryNote(42).Should().Be("/print/delivery-notes/42");
        PrintRoutes.DeliveryNote(42, download: true).Should().Be("/print/delivery-notes/42?download=true");
        PrintRoutes.PaymentReceipt(7, "Official").Should().Be("/print/payments/7/receipt?format=Official");
        PrintRoutes.PaymentReceipt(7, "X", download: true).Should().Be("/print/payments/7/receipt?format=X&download=true");
    }

    [Fact]
    public async Task AuthClient_Login_SendsCredentialsDeviceTokenAndClientIp()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK,
            "{\"accessToken\":\"a\",\"accessTokenExpiresAtUtc\":\"2026-11-04T12:15:00Z\",\"refreshToken\":\"r\",\"mustChangePassword\":false," +
            "\"user\":{\"id\":\"u1\",\"userName\":\"ana\",\"displayName\":\"Ana\",\"roles\":[\"Ventas\"]},\"requiresTwoFactor\":false}");
        var client = new AuthApiClient(new SingleClientFactory(handler));

        var result = await client.LoginAsync("ana", "Secreta12345", "device-1", "203.0.113.9", CancellationToken.None);

        handler.Path.Should().Be("/api/auth/login");
        handler.ForwardedFor.Should().Be("203.0.113.9");
        handler.Body.Should().Contain("\"userName\":\"ana\"").And.Contain("\"deviceToken\":\"device-1\"");
        result.Tokens!.User.DisplayName.Should().Be("Ana");
        result.Tokens.AccessTokenExpiresAtUtc.Should().Be(new DateTime(2026, 11, 4, 12, 15, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task AuthClient_Login_MapsTwoFactorAndErrors()
    {
        var twoFactor = await new AuthApiClient(new SingleClientFactory(new RecordingHandler(HttpStatusCode.OK,
            "{\"twoFactorToken\":\"challenge-1\",\"requiresTwoFactor\":true}"))).LoginAsync("ana", "x", null, null, CancellationToken.None);
        var failed = await new AuthApiClient(new SingleClientFactory(new RecordingHandler(HttpStatusCode.Unauthorized,
            "{\"error\":\"Cuenta bloqueada temporalmente. Intente más tarde.\"}"))).LoginAsync("ana", "x", null, null, CancellationToken.None);

        twoFactor.RequiresTwoFactor.Should().BeTrue();
        twoFactor.TwoFactorToken.Should().Be("challenge-1");
        failed.Tokens.Should().BeNull();
        failed.Error.Should().Be("Cuenta bloqueada temporalmente. Intente más tarde.");
    }

    private static ClaimsPrincipal User(string role) => new(new ClaimsIdentity(
    [
        new Claim(SpcClaimTypes.UserId, "u1"),
        new Claim(SpcClaimTypes.UserName, "prueba"),
        new Claim(SpcClaimTypes.DisplayName, "Usuario Prueba"),
        new Claim(SpcClaimTypes.Role, role)
    ], "Cookies", SpcClaimTypes.UserName, SpcClaimTypes.Role));

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.test") };
    }

    private sealed class RecordingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public string? ForwardedFor { get; private set; }
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.AbsolutePath;
            ForwardedFor = request.Headers.TryGetValues("X-Forwarded-For", out var values) ? values.Single() : null;
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
