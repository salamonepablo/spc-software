extern alias SPCWEB;

using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Resources;
using FluentAssertions;
using CustomersResource = SPCWEB::SPC.Web.CustomersResource;
using ValidationMessageTexts = SPCWEB::SPC.Web.Localization.ValidationMessageTexts;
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
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.CreateCustomerDto), "CustomersResource")]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.UpdateCustomerDto), "CustomersResource")]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.CreateProductDto), "ProductsResource")]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.UpdateProductDto), "ProductsResource")]
    public void DtoValidationMessages_AreResourceNamesPresentInBothLanguages(Type dto, string group)
    {
        var names = dto.GetProperties()
            .SelectMany(property => property.GetCustomAttributes<ValidationAttribute>())
            .Select(attribute => attribute.ErrorMessage)
            .Where(message => message is not null)
            .Select(message => ValidationMessageTexts.Find(message!).Name)
            .Distinct()
            .ToList();

        names.Should().NotBeEmpty();
        TextsOf(group, CultureInfo.InvariantCulture).Keys.Should().Contain(names);
        EnglishTextsOf(group).Keys.Should().Contain(names);
    }

    [Theory]
    [InlineData("Validation_MaxLength|50", "Validation_MaxLength", "50")]
    [InlineData("Validation_Email", "Validation_Email", null)]
    public void ValidationMessageTexts_SplitsTheResourceNameFromItsArgument(string message, string name, string? argument)
    {
        var found = ValidationMessageTexts.Find(message);

        found.Name.Should().Be(name);
        found.Argument.Should().Be(argument);
    }
}
