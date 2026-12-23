using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using SPC.Tests.Infrastructure;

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
            inline.Should().Contain($"nonce=\"{nonce}\"");
        }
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

    [GeneratedRegex("'nonce-(?<nonce>[^']+)'")]
    private static partial Regex NonceSource();
}
