extern alias SPCWEB;

using FluentAssertions;
using LanguageReturnUrl = SPCWEB::SPC.Web.Localization.LanguageReturnUrl;

namespace SPC.Tests.Unit.WebSecurity;

public sealed class LanguageReturnUrlTests
{
    [Theory]
    [InlineData("/clientes", "/clientes?languageSaveFailed=1")]
    [InlineData("/clientes?page=2", "/clientes?page=2&languageSaveFailed=1")]
    [InlineData("/clientes?languageSaveFailed=1", "/clientes?languageSaveFailed=1")]
    [InlineData("/clientes?page=2&languageSaveFailed=1", "/clientes?page=2&languageSaveFailed=1")]
    [InlineData("", "/?languageSaveFailed=1")]
    public void WithFlag_AddsTheFlagOnceWithAValidSeparator(string url, string expected)
    {
        LanguageReturnUrl.WithFlag(url).Should().Be(expected);
    }
}
