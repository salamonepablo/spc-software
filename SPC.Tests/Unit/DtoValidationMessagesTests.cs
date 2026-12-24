extern alias SPCWEB;

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using CreateCustomerDto = SPCWEB::SPC.Web.Services.Models.CreateCustomerDto;
using CreateProductDto = SPCWEB::SPC.Web.Services.Models.CreateProductDto;
using CustomersResource = SPCWEB::SPC.Web.CustomersResource;
using ProductsResource = SPCWEB::SPC.Web.ProductsResource;
using UpdateCustomerDto = SPCWEB::SPC.Web.Services.Models.UpdateCustomerDto;
using UpdateProductDto = SPCWEB::SPC.Web.Services.Models.UpdateProductDto;
using ValidationMessageTexts = SPCWEB::SPC.Web.Localization.ValidationMessageTexts;

namespace SPC.Tests.Unit;

/// <summary>
/// Validation messages of the customers and products request DTOs (i18n S1, S6): the attributes carry resource names
/// (no Spanish text) and the screens translate them in the request language.
/// </summary>
public class DtoValidationMessagesTests
{
    private static IStringLocalizer Localizer<T>() =>
        new StringLocalizer<T>(
            new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

    private static List<string> MessagesOf(object dto)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true);
        return results.Select(result => result.ErrorMessage!).ToList();
    }

    private static List<string> InCulture<T>(string language, IEnumerable<string> messages)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var localizer = Localizer<T>();
            return messages.Select(message => ValidationMessageTexts.Translate(localizer, message)).ToList();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    [Theory]
    [InlineData(typeof(CreateCustomerDto))]
    [InlineData(typeof(UpdateCustomerDto))]
    [InlineData(typeof(CreateProductDto))]
    [InlineData(typeof(UpdateProductDto))]
    public void DtoAttributes_CarryResourceNames_NotSpanishTexts(Type dto)
    {
        var messages = dto.GetProperties()
            .SelectMany(property => property.GetCustomAttributes<ValidationAttribute>())
            .Select(attribute => attribute.ErrorMessage)
            .Where(message => message is not null)
            .ToList();

        messages.Should().NotBeEmpty();
        messages.Should().OnlyContain(message => message!.StartsWith("Validation_", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("es-AR", "La Razón Social es requerida")]
    [InlineData("en-US", "Company name is required")]
    public void Customer_Empty_ShowsTheRequiredMessageInTheLanguage(string language, string expected)
    {
        var messages = MessagesOf(new CreateCustomerDto { CompanyName = "" });

        InCulture<CustomersResource>(language, messages).Should().Equal(expected);
    }

    [Theory]
    [InlineData("es-AR", "Máximo 200 caracteres")]
    [InlineData("en-US", "Maximum 200 characters")]
    public void Customer_TooLong_ShowsTheMaximumLengthInTheLanguage(string language, string expected)
    {
        var messages = MessagesOf(new UpdateCustomerDto { CompanyName = new string('x', 201) });

        InCulture<CustomersResource>(language, messages).Should().Equal(expected);
    }

    [Theory]
    [InlineData("es-AR", "Email inválido", "Debe estar entre 0 y 100")]
    [InlineData("en-US", "Invalid email", "Must be between 0 and 100")]
    public void Customer_BadEmailAndDiscount_AreTranslated(string language, string email, string percent)
    {
        var messages = MessagesOf(new CreateCustomerDto { CompanyName = "Norte", Email = "not-an-email", DiscountPercent = 150 });

        InCulture<CustomersResource>(language, messages).Should().BeEquivalentTo(email, percent);
    }

    [Theory]
    [InlineData("es-AR", "El código es requerido", "La descripción es requerida")]
    [InlineData("en-US", "Code is required", "Description is required")]
    public void Product_Empty_ShowsTheRequiredMessagesInTheLanguage(string language, string code, string description)
    {
        var messages = MessagesOf(new CreateProductDto { Code = "", Description = "" });

        InCulture<ProductsResource>(language, messages).Should().BeEquivalentTo(code, description);
    }

    [Theory]
    [InlineData("es-AR", "Máximo 50 caracteres", "Máximo 300 caracteres", "Debe ser mayor o igual a 0")]
    [InlineData("en-US", "Maximum 50 characters", "Maximum 300 characters", "Must be greater than or equal to 0")]
    public void Product_TooLongAndNegative_AreTranslated(string language, string code, string description, string nonNegative)
    {
        var messages = MessagesOf(new UpdateProductDto { Code = new string('c', 51), Description = new string('d', 301), SalePrice = -1 });

        InCulture<ProductsResource>(language, messages).Should().BeEquivalentTo(code, description, nonNegative);
    }

    [Fact]
    public void Translate_LeavesMessagesThatAreNotResourceNamesAlone()
    {
        InCulture<CustomersResource>("en-US", ["The field Price must be a number."]).Should().Equal("The field Price must be a number.");
    }
}
