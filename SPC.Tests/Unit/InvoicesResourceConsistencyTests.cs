extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Resources;
using FluentAssertions;
using SPC.Shared.Security;
using InvoicesResource = SPCWEB::SPC.Web.InvoicesResource;

namespace SPC.Tests.Unit;

/// <summary>
/// The invoices, credit notes and debit notes texts of every supported language (i18n S1): the default resx and one
/// resx per other language must have the same names, all with non-empty values.
/// </summary>
public class InvoicesResourceConsistencyTests
{
    private static readonly ResourceManager Manager =
        new("SPC.Web.Resources.InvoicesResource", typeof(InvoicesResource).Assembly);

    public static TheoryData<string> OtherLanguages()
    {
        var data = new TheoryData<string>();
        foreach (var language in SupportedLanguages.All.Where(language => language != SupportedLanguages.Default))
        {
            data.Add(language);
        }

        return data;
    }

    private static Dictionary<string, string?>? TextsOf(CultureInfo culture)
    {
        var set = Manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set?.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value as string);
    }

    [Fact]
    public void DefaultResource_HasNamesWithNonEmptyValues()
    {
        var texts = TextsOf(CultureInfo.InvariantCulture);

        texts.Should().NotBeNullOrEmpty();
        texts!.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(OtherLanguages))]
    public void EveryOtherLanguage_HasExactlyTheDefaultNamesWithNonEmptyValues(string language)
    {
        var defaults = TextsOf(CultureInfo.InvariantCulture)!;
        var culture = CultureInfo.GetCultureInfo(language);

        var texts = TextsOf(culture) ?? TextsOf(culture.Parent);

        texts.Should().NotBeNull($"InvoicesResource.{language}.resx (or its language family) must exist");
        texts!.Keys.Except(defaults.Keys).Should().BeEmpty("names only in the {0} resx", language);
        defaults.Keys.Except(texts.Keys).Should().BeEmpty("names missing in the {0} resx", language);
        texts.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).Should().BeEmpty();
    }
}
