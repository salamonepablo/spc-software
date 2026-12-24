extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.Json;
using FluentAssertions;
using DocumentTypeTexts = SPCWEB::SPC.Web.Localization.DocumentTypeTexts;
using DocumentTypesResource = SPCWEB::SPC.Web.DocumentTypesResource;
using AllocationPickerState = SPCWEB::SPC.Web.Components.Payments.AllocationPickerState;
using PaymentsResource = SPCWEB::SPC.Web.PaymentsResource;
using PaymentAllocationDto = SPCWEB::SPC.Web.Services.Models.PaymentAllocationDto;
using ReceivableDocumentDto = SPCWEB::SPC.Web.Services.Models.ReceivableDocumentDto;

namespace SPC.Tests.Unit;

/// <summary>
/// S1 (polish): document names follow the user's language, built from the stable document type code and the
/// structured parts the API sends; an unknown or missing code shows the API description.
/// </summary>
public class DocumentTypeTextsTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-AR");

    [Theory]
    [InlineData("en-US", "invoice", "A", 2, 9992, "Invoice A 0002-00009992")]
    [InlineData("es-AR", "invoice", "A", 2, 9992, "Factura A 0002-00009992")]
    [InlineData("en-US", "debit_note", "B", 2, 15, "Debit note B 0002-00000015")]
    [InlineData("es-AR", "debit_note", "B", 2, 15, "Nota de Débito B 0002-00000015")]
    [InlineData("en-US", "quote", null, null, 142303, "Quote 142303")]
    [InlineData("es-AR", "quote", null, null, 142303, "Presupuesto 142303")]
    [InlineData("en-US", "internal_debit_note", "B", null, 77, "IDN B 77")]
    [InlineData("es-AR", "internal_debit_note", "B", null, 77, "NDI B 77")]
    [InlineData("en-US", "credit_note", "A", 1, 3, "Credit note A 0001-00000003")]
    [InlineData("es-AR", "credit_note", "A", 1, 3, "Nota de Crédito A 0001-00000003")]
    [InlineData("en-US", "delivery_note", null, 1, 5, "Delivery note 0001-00000005")]
    [InlineData("es-AR", "delivery_note", null, 1, 5, "Remito 0001-00000005")]
    [InlineData("en-US", "payment", null, null, 55, "Payment 55")]
    [InlineData("es-AR", "payment", null, null, 55, "Pago 55")]
    public void Describe_ComposesTheNameInTheCultureWithLetterAndNumber(string culture, string code, string? letter, int? pointOfSale, long number, string expected)
    {
        DocumentTypeTexts.Describe(code, letter, pointOfSale, number, "fallback", CultureInfo.GetCultureInfo(culture)).Should().Be(expected);
    }

    [Theory]
    [InlineData("unknown_kind")]
    [InlineData("")]
    [InlineData(null)]
    public void Describe_UnknownOrMissingCode_FallsBackToTheApiDescription(string? code)
    {
        DocumentTypeTexts.Describe(code, "A", 2, 9, "Factura A 0002-00000009", English).Should().Be("Factura A 0002-00000009");
    }

    [Theory]
    [InlineData("en-US", "PR", "Quote")]
    [InlineData("es-AR", "PR", "Presupuesto")]
    [InlineData("en-US", "PG", "Payment")]
    [InlineData("es-AR", "PG", "Pago")]
    [InlineData("en-US", "FA", "Invoice A")]
    [InlineData("es-AR", "FA", "Factura A")]
    [InlineData("en-US", "NCB", "Credit Note B")]
    [InlineData("es-AR", "NDA", "Nota de Débito A")]
    [InlineData("en-US", "SI", "Initial balance")]
    public void MovementLabel_TranslatesTheShortCodeOfTheCurrentAccountMovement(string culture, string shortCode, string expected)
    {
        DocumentTypeTexts.MovementLabel(shortCode, "label of the API", CultureInfo.GetCultureInfo(culture)).Should().Be(expected);
    }

    [Theory]
    [InlineData("es-AR", "FA", "Invoice A", "Factura A", "Factura A")]
    [InlineData("en-US", "FA", "Factura A", "Factura A", "Invoice A")]
    [InlineData("en-US", "PG", "Payment", "Pago", "Payment")]
    [InlineData("es-AR", "FA", "Factura A emitida en mostrador", "Factura A", "Factura A emitida en mostrador")]
    [InlineData("en-US", "FA", "Invoice A issued at the counter", "Factura A", "Invoice A issued at the counter")]
    [InlineData("es-AR", "FA", null, "Factura A", "Factura A")]
    [InlineData("en-US", "FA", "  ", "Factura A", "Invoice A")]
    [InlineData("en-US", "ZZ", null, "Etiqueta", "Etiqueta")]
    [InlineData("en-US", "ZZ", "Detalle propio", "Etiqueta", "Detalle propio")]
    public void MovementTooltip_KeepsTheDescriptiveApiTooltip_AndTranslatesOnlyAPlainLabel(string culture, string shortCode, string? tooltip, string label, string expected)
    {
        DocumentTypeTexts.MovementTooltip(shortCode, tooltip, label, CultureInfo.GetCultureInfo(culture)).Should().Be(expected);
    }

    [Fact]
    public void MovementLabel_UnknownShortCode_FallsBackToTheApiLabel()
    {
        DocumentTypeTexts.MovementLabel("ZZ", "Etiqueta", English).Should().Be("Etiqueta");
        DocumentTypeTexts.MovementLabel(null, null, English).Should().BeNull();
    }

    [Fact]
    public void Dtos_ReadTheCodeAndStructuredPartsSentByTheApi()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var document = JsonSerializer.Deserialize<ReceivableDocumentDto>(
            "{\"documentKind\":\"Invoice\",\"documentId\":9,\"description\":\"Factura A 0002-00000009\",\"documentTypeCode\":\"invoice\",\"documentLetter\":\"A\",\"pointOfSale\":2,\"number\":9}", options)!;
        var allocation = JsonSerializer.Deserialize<PaymentAllocationDto>(
            "{\"id\":3,\"documentKind\":\"Quote\",\"documentDescription\":\"Presupuesto 5\",\"documentTypeCode\":\"quote\",\"number\":5}", options)!;
        var legacy = JsonSerializer.Deserialize<ReceivableDocumentDto>("{\"documentKind\":\"Invoice\",\"description\":\"Factura A 0002-00000009\"}", options)!;

        document.DocumentTypeCode.Should().Be("invoice");
        document.DocumentLetter.Should().Be("A");
        document.PointOfSale.Should().Be(2);
        document.Number.Should().Be(9);
        allocation.DocumentTypeCode.Should().Be("quote");
        allocation.Number.Should().Be(5);
        legacy.DocumentTypeCode.Should().BeNull("responses without the code still work");
    }

    [Fact]
    public void Picker_NamesDocumentsAndValidationMessagesInTheCultureOfTheUser()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            var invoice = new ReceivableDocumentDto
            {
                DocumentKind = "Invoice", DocumentId = 1, Description = "Factura A 0002-00009992", DocumentTypeCode = "invoice",
                DocumentLetter = "A", PointOfSale = 2, Number = 9992, Outstanding = 10m, Total = 10m, Status = "Pending"
            };
            var quote = new ReceivableDocumentDto
            {
                DocumentKind = "Quote", DocumentId = 2, Description = "Presupuesto 142303", DocumentTypeCode = "quote",
                Number = 142303, Outstanding = 10m, Total = 10m, Status = "Pending"
            };
            var unknown = new ReceivableDocumentDto { DocumentKind = "Other", DocumentId = 3, Description = "Documento raro", DocumentTypeCode = "mystery", Outstanding = 10m, Total = 10m };

            CultureInfo.CurrentUICulture = English;
            var state = new AllocationPickerState(Localizer());
            state.SetAvailableAmount(1000m);
            state.SetDocuments([invoice, quote, unknown]);

            state.Describe(invoice).Should().Be("Invoice A 0002-00009992");
            state.Describe(quote).Should().Be("Quote 142303");
            state.Describe(unknown).Should().Be("Documento raro");
            state.SetSelected(state.Rows[0], true);
            state.SetSelected(state.Rows[1], true);
            state.SetAmount(state.Rows[0], 50m);
            state.SetAmount(state.Rows[1], 0m);
            state.Errors.Should().Contain("The amount allocated to Invoice A 0002-00009992 exceeds its outstanding balance.");
            state.Errors.Should().Contain("The amount allocated to Quote 142303 must be greater than zero.");

            CultureInfo.CurrentUICulture = Spanish;
            state.Describe(invoice).Should().Be("Factura A 0002-00009992");
            state.Errors.Should().Contain("El importe imputado a Presupuesto 142303 debe ser mayor a cero.");

            new AllocationPickerState().Describe(quote).Should().Be("Presupuesto 142303", "a state without localizer keeps the Spanish names");
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void ResourcePair_HasTheSameNamesWithNonEmptyValues()
    {
        var manager = new ResourceManager("SPC.Web.Resources.DocumentTypesResource", typeof(DocumentTypesResource).Assembly);
        var defaults = Texts(manager, CultureInfo.InvariantCulture)!;
        var english = Texts(manager, English) ?? Texts(manager, English.Parent);

        defaults.Should().NotBeEmpty();
        english.Should().NotBeNull("DocumentTypesResource.en.resx must exist");
        english!.Keys.Except(defaults.Keys).Should().BeEmpty();
        defaults.Keys.Except(english.Keys).Should().BeEmpty();
        defaults.Concat(english).Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Should().BeEmpty();
    }

    private static Dictionary<string, string?>? Texts(ResourceManager manager, CultureInfo culture) =>
        manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?
            .Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value as string);

    private static Microsoft.Extensions.Localization.IStringLocalizer<PaymentsResource> Localizer() =>
        new Microsoft.Extensions.Localization.StringLocalizer<PaymentsResource>(
            new Microsoft.Extensions.Localization.ResourceManagerStringLocalizerFactory(
                Microsoft.Extensions.Options.Options.Create(new Microsoft.Extensions.Localization.LocalizationOptions { ResourcesPath = "Resources" }),
                Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance));
}
