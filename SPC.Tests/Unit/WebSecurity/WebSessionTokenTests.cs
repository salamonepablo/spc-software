extern alias SPCWEB;

using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using BearerTokenHandler = SPCWEB::SPC.Web.Security.BearerTokenHandler;
using ICurrentSessionAccessor = SPCWEB::SPC.Web.Security.ICurrentSessionAccessor;
using ISessionExpiredNotifier = SPCWEB::SPC.Web.Security.ISessionExpiredNotifier;
using ITokenRefreshClient = SPCWEB::SPC.Web.Security.ITokenRefreshClient;
using MemoryUserTokenStore = SPCWEB::SPC.Web.Security.MemoryUserTokenStore;
using SessionTokenService = SPCWEB::SPC.Web.Security.SessionTokenService;
using TokenRefreshResult = SPCWEB::SPC.Web.Security.TokenRefreshResult;
using UserSessionTokens = SPCWEB::SPC.Web.Security.UserSessionTokens;
using WebSessionOptions = SPCWEB::SPC.Web.Security.WebSessionOptions;

namespace SPC.Tests.Unit.WebSecurity;

/// <summary>
/// Server-side token store, proactive refresh and bearer forwarding of the Web BFF (S5, L8).
/// </summary>
public sealed class WebSessionTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TokenStore_SetGetRemove_RoundTripsBySessionId()
    {
        var store = CreateStore();
        var tokens = new UserSessionTokens("access-1", Now.UtcDateTime.AddMinutes(15), "refresh-1");

        await store.SetAsync("s1", tokens);

        (await store.GetAsync("s1")).Should().Be(tokens);
        (await store.GetAsync("s2")).Should().BeNull();

        await store.RemoveAsync("s1");

        (await store.GetAsync("s1")).Should().BeNull();
    }

    [Fact]
    public async Task TokenStore_ReplacingTokens_KeepsOnlyTheLatestPair()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime, "refresh-1"));
        await store.SetAsync("s1", new UserSessionTokens("access-2", Now.UtcDateTime.AddMinutes(15), "refresh-2"));

        (await store.GetAsync("s1"))!.RefreshToken.Should().Be("refresh-2");
    }

    [Fact]
    public async Task Handler_AttachesBearerTokenOfTheCurrentSession()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime.AddMinutes(10), "refresh-1"));
        var refresh = new CountingRefreshClient();
        var api = new StubApi(_ => HttpStatusCode.OK);
        using var client = CreateClient(store, refresh, api, out _);

        var response = await client.GetAsync("/api/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        api.AuthorizationHeaders.Should().Equal("Bearer access-1");
        refresh.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Handler_WithoutSession_SendsNoAuthorizationHeader()
    {
        var store = CreateStore();
        var api = new StubApi(_ => HttpStatusCode.OK);
        using var client = CreateClient(store, new CountingRefreshClient(), api, out var notifier, sessionId: null);

        await client.GetAsync("/api/clientes");

        api.AuthorizationHeaders.Should().Equal("<none>");
        notifier.Notifications.Should().Be(0);
    }

    [Fact]
    public async Task Handler_RefreshesNearExpiryTokenExactlyOnce_UnderConcurrentCalls()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-old", Now.UtcDateTime.AddSeconds(30), "refresh-old"));
        var refresh = new CountingRefreshClient(delay: TimeSpan.FromMilliseconds(100));
        var api = new StubApi(_ => HttpStatusCode.OK);
        using var client = CreateClient(store, refresh, api, out _);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.GetAsync("/api/clientes")));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        refresh.Calls.Should().Be(1);
        refresh.ReceivedRefreshTokens.Should().Equal("refresh-old");
        api.AuthorizationHeaders.Should().HaveCount(10).And.OnlyContain(h => h == "Bearer access-new-1");
        (await store.GetAsync("s1"))!.RefreshToken.Should().Be("refresh-new-1");
    }

    [Fact]
    public async Task Handler_DoesNotRefresh_WhenTokenExpiresInMoreThanSixtySeconds()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime.AddSeconds(61), "refresh-1"));
        var refresh = new CountingRefreshClient();
        using var client = CreateClient(store, refresh, new StubApi(_ => HttpStatusCode.OK), out _);

        await client.GetAsync("/api/clientes");

        refresh.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Handler_On401_RefreshesOnceAndRetriesWithTheNewToken()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime.AddMinutes(10), "refresh-1"));
        var refresh = new CountingRefreshClient();
        var api = new StubApi(request => request.Headers.Authorization?.Parameter == "access-1"
            ? HttpStatusCode.Unauthorized
            : HttpStatusCode.OK);
        using var client = CreateClient(store, refresh, api, out var notifier);

        var response = await client.GetAsync("/api/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        refresh.Calls.Should().Be(1);
        api.AuthorizationHeaders.Should().Equal("Bearer access-1", "Bearer access-new-1");
        notifier.Notifications.Should().Be(0);
        (await store.GetAsync("s1")).Should().NotBeNull();
    }

    [Fact]
    public async Task Handler_On401AfterRefresh_MarksSessionInvalidAndNotifies()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime.AddMinutes(10), "refresh-1"));
        var refresh = new CountingRefreshClient();
        var api = new StubApi(_ => HttpStatusCode.Unauthorized);
        using var client = CreateClient(store, refresh, api, out var notifier);

        var response = await client.GetAsync("/api/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        refresh.Calls.Should().Be(1);
        (await store.GetAsync("s1")).Should().BeNull();
        notifier.Notifications.Should().Be(1);
    }

    [Fact]
    public async Task Handler_WhenRefreshIsRejected_MarksSessionInvalidWithoutCallingTheApi()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime.AddSeconds(5), "refresh-1"));
        var refresh = new CountingRefreshClient(reject: true);
        var api = new StubApi(_ => HttpStatusCode.OK);
        using var client = CreateClient(store, refresh, api, out var notifier);

        var response = await client.GetAsync("/api/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        api.AuthorizationHeaders.Should().BeEmpty();
        (await store.GetAsync("s1")).Should().BeNull();
        notifier.Notifications.Should().Be(1);
    }

    [Fact]
    public async Task Handler_WhenSessionHasNoStoredTokens_NotifiesExpiredSession()
    {
        var store = CreateStore();
        var api = new StubApi(_ => HttpStatusCode.OK);
        using var client = CreateClient(store, new CountingRefreshClient(), api, out var notifier);

        var response = await client.GetAsync("/api/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        api.AuthorizationHeaders.Should().BeEmpty();
        notifier.Notifications.Should().Be(1);
    }

    [Fact]
    public async Task Handler_WhenRefreshEndpointIsUnavailable_KeepsTheSession()
    {
        var store = CreateStore();
        await store.SetAsync("s1", new UserSessionTokens("access-1", Now.UtcDateTime.AddSeconds(5), "refresh-1"));
        var refresh = new CountingRefreshClient(unavailable: true);
        using var client = CreateClient(store, refresh, new StubApi(_ => HttpStatusCode.OK), out var notifier);

        await client.GetAsync("/api/clientes");

        (await store.GetAsync("s1"))!.RefreshToken.Should().Be("refresh-1");
        notifier.Notifications.Should().Be(0);
    }

    private static MemoryUserTokenStore CreateStore() =>
        new(new MemoryCache(new MemoryCacheOptions()), Options.Create(new WebSessionOptions()));

    private static HttpClient CreateClient(
        MemoryUserTokenStore store,
        CountingRefreshClient refresh,
        StubApi api,
        out CountingNotifier notifier,
        string? sessionId = "s1")
    {
        notifier = new CountingNotifier();
        var tokens = new SessionTokenService(store, refresh, new FixedTimeProvider(Now), NullLogger<SessionTokenService>.Instance);
        var handler = new BearerTokenHandler(new FixedSessionAccessor(sessionId), tokens, notifier) { InnerHandler = api };
        return new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedSessionAccessor(string? sessionId) : ICurrentSessionAccessor
    {
        public ValueTask<string?> GetSessionIdAsync() => ValueTask.FromResult(sessionId);
    }

    private sealed class CountingNotifier : ISessionExpiredNotifier
    {
        private int _notifications;

        public int Notifications => _notifications;

        public void NotifySessionExpired() => Interlocked.Increment(ref _notifications);
    }

    private sealed class CountingRefreshClient(TimeSpan? delay = null, bool reject = false, bool unavailable = false) : ITokenRefreshClient
    {
        private int _calls;
        private readonly List<string> _received = [];

        public int Calls => _calls;

        public IReadOnlyList<string> ReceivedRefreshTokens
        {
            get { lock (_received) { return _received.ToList(); } }
        }

        public async Task<TokenRefreshResult> RefreshAsync(string refreshToken, string? clientIp, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _calls);
            lock (_received)
            {
                _received.Add(refreshToken);
            }

            if (delay is { } wait)
            {
                await Task.Delay(wait, cancellationToken);
            }

            if (reject)
            {
                return TokenRefreshResult.Rejected();
            }

            if (unavailable)
            {
                return TokenRefreshResult.Unavailable();
            }

            return TokenRefreshResult.Success(new UserSessionTokens(
                $"access-new-{call}", Now.UtcDateTime.AddMinutes(15), $"refresh-new-{call}"));
        }
    }

    private sealed class StubApi(Func<HttpRequestMessage, HttpStatusCode> respond) : HttpMessageHandler
    {
        private readonly List<string> _headers = [];

        public IReadOnlyList<string> AuthorizationHeaders
        {
            get { lock (_headers) { return _headers.ToList(); } }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_headers)
            {
                _headers.Add(request.Headers.Authorization?.ToString() ?? "<none>");
            }

            return Task.FromResult(new HttpResponseMessage(respond(request)) { Content = new StringContent("{}") });
        }
    }
}
