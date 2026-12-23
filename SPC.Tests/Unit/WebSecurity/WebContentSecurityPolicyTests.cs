extern alias SPCWEB;

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SPC.Tests.Infrastructure;
using CspNonce = SPCWEB::SPC.Web.Security.CspNonce;

namespace SPC.Tests.Unit.WebSecurity;

/// <summary>
/// The Web document carries a single CSP whose script-src uses a per-request nonce instead of 'unsafe-inline' (S7, T8b).
/// </summary>
public sealed partial class WebContentSecurityPolicyTests
{
    [Fact]
    public async Task LoginPage_HasExactlyOneCspHeader_WithFrameAncestorsNone()
    {
        using var factory = new SpcWebFrontendFactory();
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/login");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var policy = response.Headers.GetValues("Content-Security-Policy").Should().ContainSingle().Subject;
        Directives(policy).Should().Contain("frame-ancestors 'none'");
    }

    [Fact]
    public async Task LoginPage_ScriptSrc_UsesANonceAndNoUnsafeInline()
    {
        using var factory = new SpcWebFrontendFactory();
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/login");

        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        var scriptSrc = Directives(policy).Single(directive => directive.StartsWith("script-src "));
        scriptSrc.Should().NotContain("'unsafe-inline'").And.NotContain("'unsafe-eval'");
        scriptSrc.Should().StartWith("script-src 'self' 'nonce-");
        Directives(policy).Should().Contain("style-src 'self' 'unsafe-inline'");
    }

    [Fact]
    public async Task EveryInlineScript_CarriesTheNonceOfItsResponse()
    {
        using var factory = new SpcWebFrontendFactory();
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/login");

        var nonce = Nonce(response.Headers.GetValues("Content-Security-Policy").Single());
        var html = await response.Content.ReadAsStringAsync();
        var scripts = ScriptTag().Matches(html).Select(match => match.Value).ToList();
        scripts.Should().Contain(tag => tag.Contains("type=\"importmap\""));
        foreach (var inline in scripts.Where(tag => !tag.Contains(" src=")))
        {
            // The attribute is HTML-encoded ('+' renders as &#x2B;); browsers decode it before matching.
            WebUtility.HtmlDecode(inline).Should().Contain($"nonce=\"{nonce}\"");
        }
    }

    [Fact]
    public void Nonce_IsSharedAcrossServiceScopesOfTheSameRequest()
    {
        // Status-code and exception re-execution create a new service scope for the same request; the page they
        // render must carry the nonce already sent in the header.
        var services = new ServiceCollection();
        services.AddHttpContextAccessor();
        services.AddScoped<CspNonce>();
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext();

        using var original = provider.CreateScope();
        using var reExecuted = provider.CreateScope();

        reExecuted.ServiceProvider.GetRequiredService<CspNonce>().Value
            .Should().Be(original.ServiceProvider.GetRequiredService<CspNonce>().Value);
    }

    [Fact]
    public void Components_HaveNoInlineEventHandlerAttributes()
    {
        // A nonce does not cover inline event attributes (onclick="..."); the CSP blocks them. Blazor's @onclick is fine.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SPC.Web", "Components"));
        var offenders = Directory.EnumerateFiles(root, "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, number: index + 1)))
            .Where(entry => InlineHandler().IsMatch(entry.line))
            .Select(entry => $"{Path.GetRelativePath(root, entry.file)}:{entry.number}")
            .ToList();

        offenders.Should().BeEmpty();
    }

    [Fact]
    public async Task Nonce_IsDifferentOnEveryRequest()
    {
        using var factory = new SpcWebFrontendFactory();
        using var browser = factory.CreateBrowser();

        using var first = await browser.GetAsync("/login");
        using var second = await browser.GetAsync("/login");

        var firstNonce = Nonce(first.Headers.GetValues("Content-Security-Policy").Single());
        var secondNonce = Nonce(second.Headers.GetValues("Content-Security-Policy").Single());
        firstNonce.Should().NotBeNullOrWhiteSpace();
        Convert.FromBase64String(firstNonce).Length.Should().BeGreaterThanOrEqualTo(16);
        secondNonce.Should().NotBe(firstNonce);
    }

    private static string[] Directives(string policy) =>
        policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string Nonce(string policy) => NonceSource().Match(policy).Groups["nonce"].Value;

    [GeneratedRegex("<script\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptTag();

    // Case-sensitive: HTML event attributes are lowercase; component parameters such as OnValidSubmit are not.
    [GeneratedRegex("(?<![@\\w])on[a-z]+\\s*=\\s*\"")]
    private static partial Regex InlineHandler();

    [GeneratedRegex("'nonce-(?<nonce>[^']+)'")]
    private static partial Regex NonceSource();
}
