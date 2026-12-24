extern alias SPCWEB;

using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SPC.Shared.Security;
using AllocationPickerState = SPCWEB::SPC.Web.Components.Payments.AllocationPickerState;
using PaymentsResource = SPCWEB::SPC.Web.PaymentsResource;
using ReceivableDocumentDto = SPCWEB::SPC.Web.Services.Models.ReceivableDocumentDto;
using SettlementStatusLabel = SPCWEB::SPC.Web.Components.Payments.SettlementStatusLabel;

namespace SPC.Tests.Unit;

/// <summary>
/// The payments, current account, stock and users texts of every supported language (i18n S1): for each group the
/// default resx and one resx per other language have the same names with non-empty values, every key used by the
/// screens exists, and the payment components that build texts in C# follow the language.
/// </summary>
public class PaymentsStockUsersResourceConsistencyTests
{
    // Resource group -> screens (relative to SPC.Web) whose texts it holds.
    private static readonly Dictionary<string, string[]> GroupSources = new()
    {
        ["Payments"] = ["Components/Payments", "Components/Pages/Payments"],
        ["CurrentAccount"] = ["Components/Pages/CuentaCorriente"],
        ["Stock"] = ["Components/Pages/Stock"],
        ["Users"] = ["Components/Pages/Users"]
    };

    public static TheoryData<string> Groups()
    {
        var data = new TheoryData<string>();
        foreach (var group in GroupSources.Keys)
        {
            data.Add(group);
        }

        return data;
    }

    public static TheoryData<string, string> GroupsAndOtherLanguages()
    {
        var data = new TheoryData<string, string>();
        foreach (var group in GroupSources.Keys)
        {
            foreach (var language in SupportedLanguages.All.Where(language => language != SupportedLanguages.Default))
            {
                data.Add(group, language);
            }
        }

        return data;
    }

    private static ResourceManager ManagerOf(string group) =>
        new($"SPC.Web.Resources.{group}Resource", typeof(PaymentsResource).Assembly);

    private static Dictionary<string, string?>? TextsOf(string group, CultureInfo culture)
    {
        var set = ManagerOf(group).GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set?.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value as string);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SPC.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("SPC.slnx not found above the test output.");
    }

    private static HashSet<string> KeysUsedBy(string group)
    {
        var used = new HashSet<string>();
        var pattern = new Regex("""(?:@|\b)T\["(?<key>[A-Za-z0-9_]+)"|PaymentTexts\.Get\([^,]+,\s*"(?<key>[A-Za-z0-9_]+)"|"(?<key>(?:Status|Alloc)_[A-Za-z0-9_]+)"\)""");
        foreach (var source in GroupSources[group])
        {
            var directory = Path.Combine(RepositoryRoot(), "SPC.Web", source);
            foreach (var file in Directory.EnumerateFiles(directory).Where(file => file.EndsWith(".razor") || file.EndsWith(".cs")))
            {
                foreach (Match match in pattern.Matches(File.ReadAllText(file)))
                {
                    used.Add(match.Groups["key"].Value);
                }
            }
        }

        return used;
    }

    private static IStringLocalizer<PaymentsResource> PaymentsLocalizer() =>
        new StringLocalizer<PaymentsResource>(
            new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

    private static ReceivableDocumentDto Document(string description, decimal outstanding) => new()
    {
        DocumentKind = "Invoice", DocumentId = 1, Description = description, Total = outstanding, Outstanding = outstanding, Status = "Pending"
    };

    [Theory]
    [MemberData(nameof(Groups))]
    public void DefaultResource_HasNamesWithNonEmptyValues(string group)
    {
        var texts = TextsOf(group, CultureInfo.InvariantCulture);

        texts.Should().NotBeNullOrEmpty();
        texts!.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(GroupsAndOtherLanguages))]
    public void EveryOtherLanguage_HasExactlyTheDefaultNamesWithNonEmptyValues(string group, string language)
    {
        var defaults = TextsOf(group, CultureInfo.InvariantCulture)!;
        var culture = CultureInfo.GetCultureInfo(language);

        var texts = TextsOf(group, culture) ?? TextsOf(group, culture.Parent);

        texts.Should().NotBeNull($"{group}Resource.{language}.resx (or its language family) must exist");
        texts!.Keys.Except(defaults.Keys).Should().BeEmpty("names only in the {0} resx", language);
        defaults.Keys.Except(texts.Keys).Should().BeEmpty("names missing in the {0} resx", language);
        texts.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public void EveryKeyUsedByTheScreens_ExistsInTheDefaultResource_AndEveryKeyIsUsed(string group)
    {
        var defaults = TextsOf(group, CultureInfo.InvariantCulture)!.Keys.ToHashSet();
        var used = KeysUsedBy(group);

        used.Should().NotBeEmpty();
        used.Except(defaults).Should().BeEmpty("keys used by the {0} screens but missing in the resx", group);
        defaults.Except(used).Should().BeEmpty("keys of the {0} resx that no screen uses", group);
    }

    [Fact]
    public void PickerState_WithoutLocalizer_UsesTheDefaultSpanishTexts()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(10m);
        state.SetDocuments([Document("Factura A 0001-00000001", 40m)]);
        state.SetSelected(state.Rows[0], true);
        state.SetAmount(state.Rows[0], 0m);

        state.Errors.Should().ContainSingle().Which.Should().Be("El importe imputado a Factura A 0001-00000001 debe ser mayor a cero.");
        SettlementStatusLabel.For("Unknown").Should().Be("Sin determinar");
        SettlementStatusLabel.For("Other").Should().Be("Other", "an unknown status is shown as received");
        SettlementStatusLabel.For(null).Should().BeEmpty();
    }

    [Fact]
    public void PickerState_AndStatusLabels_FollowTheCultureOfTheLocalizer()
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            var localizer = PaymentsLocalizer();
            var state = new AllocationPickerState(localizer);
            state.SetAvailableAmount(50m);
            state.SetDocuments([Document("Invoice A 1", 40m), Document("Invoice A 2", 40m)]);
            state.SetSelected(state.Rows[0], true);
            state.SetSelected(state.Rows[1], true);
            state.SetAmount(state.Rows[0], 40.01m);
            state.SetAmount(state.Rows[1], 10.005m);

            state.Errors.Should().BeEquivalentTo(
                "The amount allocated to Invoice A 1 exceeds its outstanding balance.",
                "The amount allocated to Invoice A 2 must have at most 2 decimals.",
                "The total allocated exceeds the available amount.");

            state.SetAmount(state.Rows[0], 0m);
            state.Errors.Should().Contain("The amount allocated to Invoice A 1 must be greater than zero.");

            SettlementStatusLabel.For("Pending", localizer).Should().Be("Pending");
            SettlementStatusLabel.For("Partial", localizer).Should().Be("Partial");
            SettlementStatusLabel.For("Paid", localizer).Should().Be("Paid");
            SettlementStatusLabel.For("Unknown", localizer).Should().Be("Undetermined");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
