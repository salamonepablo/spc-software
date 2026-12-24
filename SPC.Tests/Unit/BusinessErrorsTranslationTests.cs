extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SPC.Shared.Errors;
using SPC.Shared.Security;
using ApiService = SPCWEB::SPC.Web.Services.ApiService;
using BusinessApiError = SPCWEB::SPC.Web.Services.BusinessApiError;
using BusinessApiErrorItem = SPCWEB::SPC.Web.Services.BusinessApiErrorItem;
using BusinessErrorsResource = SPCWEB::SPC.Web.BusinessErrorsResource;
using BusinessErrorTexts = SPCWEB::SPC.Web.Localization.BusinessErrorTexts;
using CreatePaymentAllocationDto = SPCWEB::SPC.Web.Services.Models.CreatePaymentAllocationDto;

namespace SPC.Tests.Unit;

/// <summary>
/// The business API error codes (i18n S1, T7b): every code of <see cref="BusinessErrorCodes"/> has a text in both
/// languages, the Web translates by code (Spanish = the API text) and falls back to the API text for an unknown or
/// missing code, and the Web client keeps the API <c>error</c> while capturing <c>code</c> and <c>parameters</c>.
/// </summary>
public class BusinessErrorsTranslationTests
{
    private static readonly ResourceManager Manager =
        new("SPC.Web.Resources.BusinessErrorsResource", typeof(BusinessErrorsResource).Assembly);

    private static readonly string[] AllCodes = ConstantsOf(typeof(BusinessErrorCodes));

    private static string[] ConstantsOf(Type type) => type
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.IsLiteral)
        .Select(field => (string)field.GetRawConstantValue()!)
        .ToArray();

    private static string ResourceNameOf(string code) => "ApiError_" + code.Replace('.', '_');

    private static Dictionary<string, string?>? TextsOf(CultureInfo culture)
    {
        var set = Manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set?.Cast<DictionaryEntry>().ToDictionary(item => (string)item.Key, item => item.Value as string);
    }

    private static IStringLocalizer Localizer() =>
        new StringLocalizer<BusinessErrorsResource>(
            new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

    private static string InCulture(string language, Func<string> action)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            return action();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    // ---- Codes <-> resources ----

    [Fact]
    public void Codes_AreUnique_AndLowerSnakeCaseExceptTheTwoGuardrailCodes()
    {
        AllCodes.Should().OnlyHaveUniqueItems().And.NotBeEmpty();
        AllCodes.Except(["INVALID_RANGE", "LARGE_RESULT"])
            .Should().OnlyContain(code => Regex.IsMatch(code, "^[a-z]+(_[a-z]+)*\\.[a-z0-9]+(_[a-z0-9]+)*$"));
        AllCodes.Should().NotIntersectWith(ConstantsOf(typeof(AuthErrorCodes)));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("en-US")]
    public void EveryCode_HasANonEmptyTextInEveryLanguage(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var texts = language == "es-AR"
            ? TextsOf(CultureInfo.InvariantCulture)
            : TextsOf(culture) ?? TextsOf(culture.Parent);

        texts.Should().NotBeNull();
        AllCodes.Select(ResourceNameOf).Except(texts!.Keys).Should().BeEmpty("every BusinessErrorCodes constant needs a text");
        texts.Where(item => string.IsNullOrWhiteSpace(item.Value)).Select(item => item.Key).Should().BeEmpty();
    }

    [Fact]
    public void BothLanguages_HaveExactlyTheCodeNames_AndTheSamePlaceholders()
    {
        var spanish = TextsOf(CultureInfo.InvariantCulture)!;
        var english = TextsOf(CultureInfo.GetCultureInfo("en-US")) ?? TextsOf(CultureInfo.GetCultureInfo("en"))!;

        spanish.Keys.Should().BeEquivalentTo(AllCodes.Select(ResourceNameOf), "the resource holds the business codes and nothing else");
        english.Keys.Should().BeEquivalentTo(spanish.Keys);
        foreach (var (name, text) in spanish)
        {
            Placeholders(english[name]).Should().Equal(Placeholders(text), $"{name} must use the same placeholders in both languages");
        }
    }

    private static string[] Placeholders(string? text) =>
        Regex.Matches(text ?? "", "\\{\\d+\\}").Select(match => match.Value).Distinct().Order().ToArray();

    // ---- Translation by code ----

    public static TheoryData<string, string[], string, string> Messages() => new()
    {
        { BusinessErrorCodes.CustomerNotFound, [], "Cliente no encontrado", "Customer not found" },
        { BusinessErrorCodes.CustomerNotFoundById, ["7"], "Cliente 7 no encontrado", "Customer 7 not found" },
        { BusinessErrorCodes.DocumentHasActiveAllocations, [],
            "No se puede anular: el comprobante tiene pagos imputados. Desimpute los pagos primero.",
            "Cannot void: the document has allocated payments. Unallocate the payments first." },
        { BusinessErrorCodes.AllocationAlreadyReversed, [], "La imputación ya está revertida", "The allocation is already reversed" },
        { BusinessErrorCodes.DeliveryNoteStockMissing, ["5", "2"],
            "No existe stock para producto 5 en depósito 2", "There is no stock for product 5 in warehouse 2" },
        { BusinessErrorCodes.CurrentAccountInvalidRange, [], "La fecha hasta debe ser mayor o igual a la fecha desde", "The end date must be on or after the start date" }
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public void Message_IsTranslatedByCode_SpanishKeepsTheApiText(string code, string[] parameters, string spanish, string english)
    {
        var error = new BusinessApiError("Texto de la API", code, parameters, []);

        InCulture("es-AR", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should().Be(spanish);
        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should().Be(english);
    }

    [Fact]
    public void Message_AllocationAmounts_AreFormattedWithTheLanguage()
    {
        var error = new BusinessApiError("x", BusinessErrorCodes.AllocationExceedsBalance, ["1234.50", "100.00"], []);

        InCulture("es-AR", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should()
            .Be("El importe imputado (1.234,50) supera el saldo pendiente del comprobante (100,00)");
        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should()
            .Be("The allocated amount (1,234.50) exceeds the document's outstanding balance (100.00)");
    }

    [Theory]
    [InlineData("99999999999999999999999999999999.99")]
    [InlineData("-99999999999999999999999999999999.99")]
    public void Message_AnOutOfRangeAmountParameter_DoesNotThrowAndFallsBackToTheApiText(string amount)
    {
        var error = new BusinessApiError("El importe es enorme", BusinessErrorCodes.AllocationExceedsBalance, [amount, "100.00"], []);

        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should().Be("El importe es enorme");
        InCulture("es-AR", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should().Be("El importe es enorme");
    }

    [Fact]
    public void Message_AnOutOfRangeAmountInAListItem_FallsBackToThatItemsApiText()
    {
        var error = new BusinessApiError("a; b", BusinessErrorCodes.AllocationInvalid, [],
        [
            new BusinessApiErrorItem("a", BusinessErrorCodes.AllocationExceedsBalance, ["99999999999999999999999999999999.99", "100.00"]),
            new BusinessApiErrorItem("b", BusinessErrorCodes.AllocationExceedsBalance, ["120.00", "100.00"])
        ]);

        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should()
            .Be("a; The allocated amount (120.00) exceeds the document's outstanding balance (100.00)");
    }

    [Fact]
    public void Message_WithAListOfCodedErrors_TranslatesEachAndJoinsThemLikeTheApi()
    {
        var error = new BusinessApiError("a; b", BusinessErrorCodes.AllocationInvalid, [],
        [
            new BusinessApiErrorItem("a", BusinessErrorCodes.AllocationExceedsBalance, ["120.00", "100.00"]),
            new BusinessApiErrorItem("b", "payments.future_rule", [])
        ]);

        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), error, null)).Should()
            .Be("The allocated amount (120.00) exceeds the document's outstanding balance (100.00); b");
    }

    [Fact]
    public void Message_UnknownOrMissingCode_FallsBackToTheApiText()
    {
        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), new BusinessApiError("Texto", "customers.future_code", [], []), "otro"))
            .Should().Be("Texto");
        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), new BusinessApiError("Texto", null, [], []), null))
            .Should().Be("Texto");
        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), null, "Solo texto")).Should().Be("Solo texto");
    }

    [Fact]
    public void Message_NothingKnown_ShowsTheLocalizedUnexpectedText()
    {
        InCulture("en-US", () => BusinessErrorTexts.Message(Localizer(), null, null)).Should().Be("The operation could not be completed. Try again.");
        InCulture("es-AR", () => BusinessErrorTexts.Message(Localizer(), null, null)).Should().Be("No se pudo completar la operación. Intente nuevamente.");
    }

    [Fact]
    public void Warning_TranslatesTheCurrentAccountGuardrailByItsExistingCode()
    {
        InCulture("es-AR", () => BusinessErrorTexts.Warning(Localizer(), "LARGE_RESULT", "texto de la API", 1500)).Should()
            .Be("La búsqueda devuelve 1.500 movimientos y puede demorar o generar un historial muy extenso.");
        InCulture("en-US", () => BusinessErrorTexts.Warning(Localizer(), "LARGE_RESULT", "texto de la API", 1500)).Should()
            .Be("The search returns 1,500 movements and may be slow or produce a very long history.");
        InCulture("en-US", () => BusinessErrorTexts.Warning(Localizer(), "NEW_RULE", "texto de la API", 3)).Should().Be("texto de la API");
        InCulture("en-US", () => BusinessErrorTexts.Warning(Localizer(), null, "texto de la API")).Should().Be("texto de la API");
    }

    // ---- The Web client keeps the API text and captures the code ----

    private static ApiService CreateService(HttpStatusCode status, string body) =>
        new(new HttpClient(new FixedHandler(status, body)) { BaseAddress = new Uri("http://localhost") }, NullLogger<ApiService>.Instance);

    [Fact]
    public async Task ApiService_RejectedAllocation_KeepsTheApiTextAndCapturesCodeAndParameters()
    {
        const string body = "{\"error\":\"El importe imputado (80.00) supera el saldo pendiente del comprobante (70.00)\"," +
                            "\"errors\":[\"El importe imputado (80.00) supera el saldo pendiente del comprobante (70.00)\"]," +
                            "\"code\":\"payments.allocation_exceeds_balance\",\"parameters\":[\"80.00\",\"70.00\"]," +
                            "\"codes\":[\"payments.allocation_exceeds_balance\"],\"errorParameters\":[[\"80.00\",\"70.00\"]]}";

        var result = await CreateService(HttpStatusCode.BadRequest, body)
            .AllocatePaymentAsync(3, [new CreatePaymentAllocationDto { DocumentKind = "Invoice", DocumentId = 1, Amount = 80m }]);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be("El importe imputado (80.00) supera el saldo pendiente del comprobante (70.00)");
        result.BusinessError.Should().NotBeNull();
        result.BusinessError!.Code.Should().Be(BusinessErrorCodes.AllocationExceedsBalance);
        result.BusinessError.Parameters.Should().Equal("80.00", "70.00");
        var detail = result.BusinessError.Items.Should().ContainSingle().Subject;
        detail.Code.Should().Be(BusinessErrorCodes.AllocationExceedsBalance);
        detail.Parameters.Should().Equal("80.00", "70.00");
    }

    [Theory]
    [InlineData("{\"error\":\"Texto sin código\"}", "Texto sin código")]
    [InlineData("not json", null)]
    public async Task ApiService_RejectionWithoutCode_StillWorks(string body, string? expectedError)
    {
        var result = await CreateService(HttpStatusCode.BadRequest, body).ReversePaymentAllocationAsync(3, 1, "motivo");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(expectedError);
        (result.BusinessError?.Code).Should().BeNull();
    }

    private sealed class FixedHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
