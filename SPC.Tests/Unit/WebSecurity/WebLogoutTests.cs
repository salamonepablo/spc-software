extern alias SPCWEB;

using System.Net;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;
using AuthApiResult = SPCWEB::SPC.Web.Services.Auth.AuthApiResult;
using AuthTokensDto = SPCWEB::SPC.Web.Services.Auth.AuthTokensDto;
using AuthUserDto = SPCWEB::SPC.Web.Services.Auth.AuthUserDto;
using IAuthApiClient = SPCWEB::SPC.Web.Services.Auth.IAuthApiClient;
using ITokenRefreshClient = SPCWEB::SPC.Web.Security.ITokenRefreshClient;
using MemoryUserTokenStore = SPCWEB::SPC.Web.Security.MemoryUserTokenStore;
using SessionTokenService = SPCWEB::SPC.Web.Security.SessionTokenService;
using TokenRefreshResult = SPCWEB::SPC.Web.Security.TokenRefreshResult;
using UserSessionTokens = SPCWEB::SPC.Web.Security.UserSessionTokens;
using WebLoginService = SPCWEB::SPC.Web.Security.WebLoginService;
using WebSessionOptions = SPCWEB::SPC.Web.Security.WebSessionOptions;

namespace SPC.Tests.Unit.WebSecurity;

/// <summary>
/// Logout revokes the API session even when the browser aborts the request, and always clears the cookie (S5, T8a).
/// </summary>
public sealed class WebLogoutTests
{
    [Fact]
    public async Task SignOut_WithAlreadyCancelledRequestToken_StillRevokesTheApiSessionAndClearsTheCookie()
    {
        var api = new RecordingAuthApi();
        var (service, store, http, auth) = await CreateAsync(api);
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();

        await service.SignOutAsync(http, aborted.Token);

        api.Revocations.Should().Equal(("access-1", "refresh-1"));
        api.RevokeTokenWasCancelled.Should().BeFalse();
        api.RevokeTokenCanTimeOut.Should().BeTrue("the revoke is bounded by its own timeout");
        (await store.GetAsync("s1")).Should().BeNull();
        auth.SignedOutSchemes.Should().Equal(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    [Fact]
    public async Task SignOut_WhenTheApiIsUnreachable_StillEndsTheLocalSessionAndClearsTheCookie()
    {
        var api = new RecordingAuthApi(failure: new HttpRequestException("connection refused"));
        var (service, store, http, auth) = await CreateAsync(api);

        await service.SignOutAsync(http, CancellationToken.None);

        api.Revocations.Should().Equal(("access-1", "refresh-1"));
        (await store.GetAsync("s1")).Should().BeNull();
        auth.SignedOutSchemes.Should().Equal(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    [Fact]
    public async Task SignOut_WhenTheApiRevokeTimesOut_StillEndsTheLocalSessionAndClearsTheCookie()
    {
        var api = new RecordingAuthApi(failure: new TaskCanceledException("timeout"));
        var (service, store, http, auth) = await CreateAsync(api);

        await service.SignOutAsync(http, CancellationToken.None);

        (await store.GetAsync("s1")).Should().BeNull();
        auth.SignedOutSchemes.Should().Equal(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    [Fact]
    public async Task Logout_RepeatedWithTheStaleCookie_LandsOnPlainLoginInsteadOfNotFound()
    {
        using var factory = new SpcWebFrontendFactory();
        factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Ventas));
        factory.Api.On("POST", "/api/auth/logout", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var browser = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });
        var jar = new Dictionary<string, string>();

        var loginHtml = await SendAsync(browser, jar, HttpMethod.Get, "/login");
        var login = await SendAsync(browser, jar, HttpMethod.Post, "/login", new()
        {
            ["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(await loginHtml.Content.ReadAsStringAsync()),
            ["_handler"] = "login",
            ["Input.UserName"] = "ana",
            ["Input.Password"] = "Example12345"
        });
        login.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var account = await SendAsync(browser, jar, HttpMethod.Get, "/account");
        var accountHtml = await account.Content.ReadAsStringAsync();
        // Full POST, not Blazor enhanced form handling, so the first click always navigates.
        accountHtml.Should().Contain("action=\"/logout\" data-enhance=\"false\"");
        var token = HtmlForms.AntiforgeryToken(accountHtml);
        var staleCookies = new Dictionary<string, string>(jar);

        // First click: the server ends the session, but the browser never applies the response (double click).
        var first = await SendAsync(browser, new Dictionary<string, string>(staleCookies), HttpMethod.Post, "/logout",
            new() { ["__RequestVerificationToken"] = token });
        first.Headers.Location!.OriginalString.Should().Be("/login");

        var second = await SendAsync(browser, new Dictionary<string, string>(staleCookies), HttpMethod.Post, "/logout",
            new() { ["__RequestVerificationToken"] = token });

        second.StatusCode.Should().Be(HttpStatusCode.Redirect);
        second.Headers.Location!.OriginalString.Should().Be("/login");
        factory.Api.Requests.Should().ContainSingle(request => request.Path == "/api/auth/logout");
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, Dictionary<string, string> jar, HttpMethod method, string path, Dictionary<string, string>? form = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (jar.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", jar.Select(cookie => $"{cookie.Key}={cookie.Value}")));
        }

        if (form is not null)
        {
            request.Content = new FormUrlEncodedContent(form);
        }

        var response = await client.SendAsync(request);
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            foreach (var cookie in cookies)
            {
                var pair = cookie.Split(';', 2)[0].Split('=', 2);
                if (pair[1].Length == 0)
                {
                    jar.Remove(pair[0]);
                }
                else
                {
                    jar[pair[0]] = pair[1];
                }
            }
        }

        return response;
    }

    private static async Task<(WebLoginService Service, MemoryUserTokenStore Store, HttpContext Http, RecordingAuthenticationService Auth)>
        CreateAsync(RecordingAuthApi api)
    {
        var store = new MemoryUserTokenStore(new MemoryCache(new MemoryCacheOptions()), Options.Create(new WebSessionOptions()));
        await store.SetAsync("s1", new UserSessionTokens("access-1", DateTime.UtcNow.AddMinutes(10), "refresh-1"));
        var sessions = new SessionTokenService(store, new NoRefreshClient(), TimeProvider.System, NullLogger<SessionTokenService>.Instance);
        var service = new WebLoginService(api, store, sessions, new EphemeralDataProtectionProvider(),
            Options.Create(new WebSessionOptions()), new TestEnvironment(), NullLogger<WebLoginService>.Instance);

        var auth = new RecordingAuthenticationService();
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton<IAuthenticationService>(auth).BuildServiceProvider()
        };
        http.Request.Scheme = "https";
        http.User = WebLoginService.CreatePrincipal(new AuthTokensDto
        {
            AccessToken = "access-1",
            RefreshToken = "refresh-1",
            User = new AuthUserDto { Id = "u1", UserName = "ana", DisplayName = "Ana", Roles = [Roles.Ventas] }
        }, "s1");
        return (service, store, http, auth);
    }

    private sealed class RecordingAuthApi(Exception? failure = null) : IAuthApiClient
    {
        public List<(string AccessToken, string RefreshToken)> Revocations { get; } = [];

        public bool RevokeTokenWasCancelled { get; private set; }

        public bool RevokeTokenCanTimeOut { get; private set; }

        public Task LogoutAsync(string accessToken, string refreshToken, CancellationToken cancellationToken)
        {
            Revocations.Add((accessToken, refreshToken));
            RevokeTokenWasCancelled = cancellationToken.IsCancellationRequested;
            RevokeTokenCanTimeOut = cancellationToken.CanBeCanceled;
            // Same behaviour as HttpClient: an already cancelled token aborts the call.
            cancellationToken.ThrowIfCancellationRequested();
            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }

        public Task<AuthApiResult> LoginAsync(string userName, string password, string? deviceToken, string? clientIp, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuthApiResult> LoginWithTwoFactorAsync(string twoFactorToken, string code, bool rememberDevice, string? clientIp, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuthApiResult> LoginWithRecoveryCodeAsync(string twoFactorToken, string recoveryCode, string? clientIp, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AuthApiResult> ChangePasswordAsync(string accessToken, string currentPassword, string newPassword, string? clientIp, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> SetPreferredLanguageAsync(string accessToken, string language, string? clientIp, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class NoRefreshClient : ITokenRefreshClient
    {
        public Task<TokenRefreshResult> RefreshAsync(string refreshToken, string? clientIp, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The stored access token is not near expiry");
    }

    private sealed class RecordingAuthenticationService : IAuthenticationService
    {
        public List<string?> SignedOutSchemes { get; } = [];

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            SignedOutSchemes.Add(scheme);
            return Task.CompletedTask;
        }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => throw new NotSupportedException();

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) =>
            throw new NotSupportedException();
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "SPC.Web";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Testing";
    }
}
