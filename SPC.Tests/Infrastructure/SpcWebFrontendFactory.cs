extern alias SPCWEB;

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using WebProgram = SPCWEB::Program;

namespace SPC.Tests.Infrastructure;

/// <summary>
/// Hosts SPC.Web in memory with every outgoing API call answered by <see cref="StubApiHandler"/>.
/// The client uses https so Secure cookies flow, and does not follow redirects.
/// </summary>
public sealed class SpcWebFrontendFactory : WebApplicationFactory<WebProgram>
{
    private readonly Dictionary<string, string?> _settings;

    public SpcWebFrontendFactory(Dictionary<string, string?>? settings = null)
    {
        _settings = new Dictionary<string, string?>
        {
            ["ApiSettings:BaseUrl"] = "https://api.test",
            ["Security:RateLimit:LoginPermitLimit"] = "1000"
        };
        foreach (var (key, value) in settings ?? [])
        {
            _settings[key] = value;
        }
    }

    public StubApiHandler Api { get; } = new();

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(_settings));
        builder.ConfigureServices(services =>
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = Api)));
    }
}

/// <summary>
/// Fake SPC.API. Routes are matched by "METHOD /path"; unmatched requests return 404. Every request is recorded.
/// </summary>
public sealed class StubApiHandler : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Func<RecordedApiRequest, HttpResponseMessage>> _routes = new();
    private readonly ConcurrentQueue<RecordedApiRequest> _requests = new();

    public IReadOnlyList<RecordedApiRequest> Requests => _requests.ToList();

    public void On(string method, string path, Func<RecordedApiRequest, HttpResponseMessage> respond) =>
        _routes[$"{method.ToUpperInvariant()} {path}"] = respond;

    public void OnJson(string method, string path, object body, HttpStatusCode status = HttpStatusCode.OK) =>
        On(method, path, _ => Json(body, status));

    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            Encoding.UTF8, "application/json")
    };

    /// <summary>
    /// Token response of /api/auth/login, /login/2fa, /login/recovery, /refresh and /change-password.
    /// </summary>
    public static object Tokens(string role, bool mustChangePassword = false, string accessToken = "access-1",
        string refreshToken = "refresh-1", string? deviceToken = null, string? preferredLanguage = null) => new
    {
        accessToken,
        accessTokenExpiresAtUtc = DateTime.UtcNow.AddMinutes(15),
        refreshToken,
        mustChangePassword,
        user = new { id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { role }, preferredLanguage },
        deviceToken,
        requiresTwoFactor = false
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var recorded = new RecordedApiRequest(
            request.Method.Method,
            request.RequestUri!.AbsolutePath,
            request.RequestUri.Query,
            request.Headers.Authorization?.ToString(),
            request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
        _requests.Enqueue(recorded);

        return _routes.TryGetValue($"{recorded.Method} {recorded.Path}", out var respond)
            ? respond(recorded)
            : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
    }
}

public sealed record RecordedApiRequest(string Method, string Path, string Query, string? Authorization, string Body);

/// <summary>
/// Reads the antiforgery token rendered by Blazor forms.
/// </summary>
public static partial class HtmlForms
{
    public static string AntiforgeryToken(string html)
    {
        var match = AntiforgeryInput().Match(html);
        if (!match.Success)
        {
            throw new InvalidOperationException("No antiforgery token in page:\n" + html);
        }

        return WebUtility.HtmlDecode(match.Groups["value"].Value);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"(?<value>[^\"]+)\"")]
    private static partial Regex AntiforgeryInput();
}
