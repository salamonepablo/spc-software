extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Resources;
using FluentAssertions;
using SPC.Shared.Security;
using DeliveryNotesResource = SPCWEB::SPC.Web.DeliveryNotesResource;
using QuotesResource = SPCWEB::SPC.Web.QuotesResource;

namespace SPC.Tests.Unit;

/// <summary>
/// The delivery notes and quotes screen texts (i18n S1): each default resx and its other-language resx must have the
/// same names, all with non-empty values.
/// </summary>
public class DeliveryNotesQuotesResourceConsistencyTests
{
    public static TheoryData<string, string> ResourcesAndLanguages()
    {
        var data = new TheoryData<string, string>();
        foreach (var resource in new[] { nameof(DeliveryNotesResource), nameof(QuotesResource) })
        {
            foreach (var language in SupportedLanguages.All.Where(language => language != SupportedLanguages.Default))
            {
                data.Add(resource, language);
            }
        }

        return data;
    }

    private static ResourceManager ManagerOf(string resource) =>
        new("SPC.Web.Resources." + resource, typeof(QuotesResource).Assembly);

    private static Dictionary<string, string?>? TextsOf(ResourceManager manager, CultureInfo culture)
    {
        var set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set?.Cast<DictionaryEntry>().ToDictionary(pair => (string)pair.Key, pair => pair.Value as string);
    }

    [Theory]
    [InlineData(nameof(DeliveryNotesResource))]
    [InlineData(nameof(QuotesResource))]
    public void DefaultResource_HasNamesWithNonEmptyValues(string resource)
    {
        var texts = TextsOf(ManagerOf(resource), CultureInfo.InvariantCulture);

        texts.Should().NotBeNull().And.NotBeEmpty();
        texts!.Where(pair => string.IsNullOrWhiteSpace(pair.Value)).Select(pair => pair.Key).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(ResourcesAndLanguages))]
    public void EveryOtherLanguage_HasExactlyTheDefaultNamesWithNonEmptyValues(string resource, string language)
    {
        var manager = ManagerOf(resource);
        var defaults = TextsOf(manager, CultureInfo.InvariantCulture)!;
        var culture = CultureInfo.GetCultureInfo(language);

        var texts = TextsOf(manager, culture) ?? TextsOf(manager, culture.Parent);

        texts.Should().NotBeNull($"{resource}.{language}.resx (or its language family) must exist");
        texts!.Keys.Except(defaults.Keys).Should().BeEmpty("names only in the {0} resx", language);
        defaults.Keys.Except(texts.Keys).Should().BeEmpty("names missing in the {0} resx", language);
        texts.Where(pair => string.IsNullOrWhiteSpace(pair.Value)).Select(pair => pair.Key).Should().BeEmpty();
    }
}
