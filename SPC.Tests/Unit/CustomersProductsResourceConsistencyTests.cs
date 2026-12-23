extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Resources;
using FluentAssertions;
using CustomersResource = SPCWEB::SPC.Web.CustomersResource;
using DtoValidationTexts = SPCWEB::SPC.Web.Localization.DtoValidationTexts;
using ProductsResource = SPCWEB::SPC.Web.ProductsResource;

namespace SPC.Tests.Unit;

/// <summary>
/// The customers and products UI texts (i18n S1): each default resx (Spanish) and its English pair must have the
/// same names, all with non-empty values; the DTO validation messages map to names present in both languages.
/// </summary>
public class CustomersProductsResourceConsistencyTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    public static TheoryData<string> Groups() => new() { "CustomersResource", "ProductsResource" };

    private static ResourceManager ManagerOf(string group) => new(
        "SPC.Web.Resources." + group,
        (group == "CustomersResource" ? typeof(CustomersResource) : typeof(ProductsResource)).Assembly);

    private static Dictionary<string, string?> TextsOf(string group, CultureInfo culture)
    {
        var set = ManagerOf(group).GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"{group} ({culture.Name}) is not embedded");
        return set.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value as string);
    }

    private static Dictionary<string, string?> EnglishTextsOf(string group)
    {
        var set = ManagerOf(group).GetResourceSet(CultureInfo.GetCultureInfo("en-US"), createIfNotExists: true, tryParents: false)
            ?? ManagerOf(group).GetResourceSet(English, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"{group}.en is not embedded");
        return set.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value as string);
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public void EnglishResource_HasTheSameNamesAsTheDefault(string group)
    {
        var spanish = TextsOf(group, CultureInfo.InvariantCulture);

        spanish.Should().NotBeEmpty();
        EnglishTextsOf(group).Keys.Should().BeEquivalentTo(spanish.Keys);
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public void Resources_HaveNonEmptyValues(string group)
    {
        TextsOf(group, CultureInfo.InvariantCulture).Where(entry => string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => entry.Key).Should().BeEmpty();
        EnglishTextsOf(group).Where(entry => string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => entry.Key).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Máximo 50 caracteres", "Validation_MaxLength", "50")]
    [InlineData("Debe ser mayor o igual a 0", "Validation_NonNegative", null)]
    [InlineData("Debe estar entre 0 y 100", "Validation_Percent", null)]
    [InlineData("Email inválido", "Validation_Email", null)]
    [InlineData("La Razón Social es requerida", "Validation_CompanyNameRequired", null)]
    [InlineData("El código es requerido", "Validation_CodeRequired", null)]
    [InlineData("La descripción es requerida", "Validation_DescriptionRequired", null)]
    public void DtoValidationTexts_MapsTheSpanishDtoMessagesToResourceNames(string message, string name, string? argument)
    {
        var mapped = DtoValidationTexts.Find(message);

        mapped.Should().NotBeNull();
        mapped!.Value.Name.Should().Be(name);
        mapped.Value.Argument.Should().Be(argument);
        var known = TextsOf("CustomersResource", CultureInfo.InvariantCulture).Keys
            .Concat(TextsOf("ProductsResource", CultureInfo.InvariantCulture).Keys);
        known.Should().Contain(name);
    }

    [Fact]
    public void DtoValidationTexts_LeavesOtherMessagesAlone()
    {
        DtoValidationTexts.Find("The field Price must be a number.").Should().BeNull();
    }
}
