extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Resources;
using FluentAssertions;
using SPC.Shared.Security;
using SharedResource = SPCWEB::SPC.Web.SharedResource;

namespace SPC.Tests.Unit;

/// <summary>
/// The UI texts of every supported language (i18n S1): the default resx and one resx per other language in
/// <see cref="SupportedLanguages.All"/> must have the same names, all with non-empty values.
/// </summary>
public class SharedResourceConsistencyTests
{
    private static readonly ResourceManager Manager =
        new("SPC.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    public static TheoryData<string> OtherLanguages()
    {
        var data = new TheoryData<string>();
        foreach (var language in SupportedLanguages.All.Where(language => language != SupportedLanguages.Default))
        {
            data.Add(language);
        }

        return data;
    }

    public static TheoryData<string> AllLanguages()
    {
        var data = new TheoryData<string>();
        foreach (var language in SupportedLanguages.All)
        {
            data.Add(language);
        }

        return data;
    }

    private static Dictionary<string, string?> DefaultTexts() => TextsOf(CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException("SharedResource.resx is not embedded");

    // "SharedResource.pt-BR.resx" or, for a language family, "SharedResource.pt.resx".
    private static Dictionary<string, string?>? TextsOfLanguage(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        return TextsOf(culture) ?? TextsOf(culture.Parent);
    }

    private static Dictionary<string, string?>? TextsOf(CultureInfo culture)
    {
        var set = Manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set?.Cast<DictionaryEntry>().ToDictionary(item => (string)item.Key, item => item.Value as string);
    }

    [Fact]
    public void DefaultResource_HasNamesWithNonEmptyValues()
    {
        var texts = DefaultTexts();

        texts.Should().NotBeEmpty();
        texts.Where(item => string.IsNullOrWhiteSpace(item.Value)).Select(item => item.Key).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(OtherLanguages))]
    public void EveryOtherLanguage_HasExactlyTheDefaultNamesWithNonEmptyValues(string language)
    {
        var defaults = DefaultTexts();

        var texts = TextsOfLanguage(language);

        texts.Should().NotBeNull($"SharedResource.{language}.resx (or its language family) must exist");
        texts!.Keys.Except(defaults.Keys).Should().BeEmpty("names only in the {0} resx", language);
        defaults.Keys.Except(texts.Keys).Should().BeEmpty("names missing in the {0} resx", language);
        texts.Where(item => string.IsNullOrWhiteSpace(item.Value)).Select(item => item.Key).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void EveryLanguage_HasItsOwnDisplayName_InEveryResource(string language)
    {
        DefaultTexts().Should().ContainKey("Language_" + language);
        foreach (var other in SupportedLanguages.All.Where(other => other != SupportedLanguages.Default))
        {
            TextsOfLanguage(other)!.Should().ContainKey("Language_" + language);
        }
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void EveryApiErrorCode_HasATextInEveryLanguage_WithItsParameterPlaceholder(string language)
    {
        var texts = language == SupportedLanguages.Default ? DefaultTexts() : TextsOfLanguage(language)!;

        foreach (var code in AuthErrorCodes.All)
        {
            var key = "ApiError_" + code.Replace('.', '_');
            texts.Should().ContainKey(key);
            texts[key].Should().NotBeNullOrWhiteSpace();
            // Keep in sync with AuthMessages.Describe (SPC.API): these are the only codes whose ErrorDetail carries a
            // Parameter (minimum length, distinct characters), so only their texts have the {0} placeholder.
            var parameterized = code is AuthErrorCodes.PasswordTooShort or AuthErrorCodes.PasswordRequiresUniqueChars;
            texts[key]!.Contains("{0}").Should().Be(parameterized, "only the parameterized codes take a value ({0})", key);
        }
    }
}
