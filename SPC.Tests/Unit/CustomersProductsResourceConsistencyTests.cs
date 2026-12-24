extern alias SPCWEB;

using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using CustomersResource = SPCWEB::SPC.Web.CustomersResource;
using ValidationMessageTexts = SPCWEB::SPC.Web.Localization.ValidationMessageTexts;
using ProductsResource = SPCWEB::SPC.Web.ProductsResource;
using CustomerFieldMessage = SPCWEB::SPC.Web.Components.Pages.Clientes.CustomerFieldMessage<string>;
using CustomerNumberFieldMessage = SPCWEB::SPC.Web.Components.Pages.Clientes.CustomerFieldMessage<decimal>;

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

    // ---- Every validated field shows its message (polish S2) ----

    private static string RepositoryFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SPC.slnx")))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull("the repository root holds SPC.slnx");
        return File.ReadAllText(Path.Combine(directory!.FullName, relativePath));
    }

    [Theory]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.CreateCustomerDto), "SPC.Web/Components/Pages/Clientes/Create.razor")]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.UpdateCustomerDto), "SPC.Web/Components/Pages/Clientes/Edit.razor")]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.CreateProductDto), "SPC.Web/Components/Pages/Productos/Create.razor")]
    [InlineData(typeof(SPCWEB::SPC.Web.Services.Models.UpdateProductDto), "SPC.Web/Components/Pages/Productos/Edit.razor")]
    public void Form_ShowsAMessageForEveryValidatedField(Type dto, string page)
    {
        var validated = dto.GetProperties()
            .Where(property => property.GetCustomAttributes<ValidationAttribute>().Any())
            .Select(property => property.Name)
            .ToList();
        var withMessage = Regex.Matches(RepositoryFile(page), @"FieldMessage For=""\(\) => \w+\.(\w+)""")
            .Select(match => match.Groups[1].Value)
            .ToList();

        validated.Should().NotBeEmpty();
        validated.Except(withMessage).Should().BeEmpty($"{page} must show the message of each validated field");
    }

    private sealed class EditContextHost : ComponentBase
    {
        [Parameter] public EditContext Context { get; set; } = default!;
        [Parameter] public RenderFragment Content { get; set; } = default!;

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.OpenComponent<CascadingValue<EditContext>>(0);
            builder.AddComponentParameter(1, "Value", Context);
            builder.AddComponentParameter(2, "ChildContent", Content);
            builder.CloseComponent();
        }
    }

    private static Task<string> RenderAsync(HtmlRenderer renderer, EditContext context, Action<Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder> content) =>
        renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<EditContextHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Context"] = context,
                ["Content"] = (RenderFragment)(builder => content(builder))
            }))).ToHtmlString());

    [Theory]
    [InlineData("es-AR", "Máximo 10 caracteres", "Debe ser mayor o igual a 0")]
    [InlineData("en-US", "Maximum 10 characters", "Must be greater than or equal to 0")]
    public async Task CustomerFieldMessage_ShowsThePostalCodeAndCreditLimitMessagesInTheLanguage(
        string language, string postalCodeMessage, string creditLimitMessage)
    {
        var dto = new SPCWEB::SPC.Web.Services.Models.CreateCustomerDto { CompanyName = "Norte", PostalCode = "12345678901", CreditLimit = -1 };
        var context = new EditContext(dto);
        var store = new ValidationMessageStore(context);
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true);
        foreach (var result in results)
        {
            foreach (var member in result.MemberNames)
            {
                store.Add(context.Field(member), result.ErrorMessage!);
            }
        }

        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var services = new ServiceCollection()
                .AddLogging()
                .AddSingleton<IOptions<LocalizationOptions>>(Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }))
                .AddSingleton<IStringLocalizerFactory, ResourceManagerStringLocalizerFactory>()
                .AddTransient(typeof(IStringLocalizer<>), typeof(StringLocalizer<>))
                .BuildServiceProvider();
            await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

            var postalCodeHtml = await RenderAsync(renderer, context, builder =>
            {
                builder.OpenComponent<CustomerFieldMessage>(0);
                builder.AddComponentParameter(1, "For", (System.Linq.Expressions.Expression<Func<string?>>)(() => dto.PostalCode));
                builder.CloseComponent();
            });
            var creditLimitHtml = await RenderAsync(renderer, context, builder =>
            {
                builder.OpenComponent<CustomerNumberFieldMessage>(0);
                builder.AddComponentParameter(1, "For", (System.Linq.Expressions.Expression<Func<decimal>>)(() => dto.CreditLimit));
                builder.CloseComponent();
            });

            System.Net.WebUtility.HtmlDecode(postalCodeHtml).Should().Contain(postalCodeMessage);
            System.Net.WebUtility.HtmlDecode(creditLimitHtml).Should().Contain(creditLimitMessage);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }
}
