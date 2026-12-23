extern alias SPCWEB;

using System.Globalization;
using FluentAssertions;
using DisplayCulture = SPCWEB::SPC.Web.Configuration.DisplayCulture;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SPC.Tests.Unit;

public class DisplayCultureTests
{
    [Fact]
    public void Configure_AppliesArgentinianDefaults_AndFormatsImplicitC0Currency()
    {
        // Arrange
        const decimal amount = 1234.56m;
        var originalDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        var originalDefaultUICulture = CultureInfo.DefaultThreadCurrentUICulture;

        try
        {
            // Act
            DisplayCulture.Configure();
            var formattedAmount = FormatCurrencyOnNewThread(amount);

            // Assert
            CultureInfo.DefaultThreadCurrentCulture.Should().BeSameAs(DisplayCulture.Culture);
            CultureInfo.DefaultThreadCurrentUICulture.Should().BeSameAs(DisplayCulture.Culture);
            formattedAmount.Should().Be(amount.ToString("C0", DisplayCulture.Culture));
            formattedAmount.Should().Contain("1.235");
            formattedAmount.Should().NotContain(DisplayCulture.Culture.NumberFormat.CurrencyDecimalSeparator);
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentCulture = originalDefaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = originalDefaultUICulture;
        }
    }

    [Fact]
    public void EnglishCulture_FormatsAmountsAndDatesTheUsWay()
    {
        var english = DisplayCulture.English;

        1234.56m.ToString("N2", english).Should().Be("1,234.56");
        new DateTime(2026, 12, 23).ToString("d", english).Should().Be("12/23/2026");
        english.Name.Should().Be("en-US");
    }

    [Fact]
    public void SpanishCulture_KeepsArgentinianNumberAndDateFormat()
    {
        var spanish = DisplayCulture.Culture;

        1234.56m.ToString("N2", spanish).Should().Be("1.234,56");
        new DateTime(2026, 12, 23).ToString("d", spanish).Should().Be(new DateTime(2026, 12, 23).ToString("d", CultureInfo.GetCultureInfo("es-AR")));
        spanish.Name.Should().Be("es-AR");
        DisplayCulture.Supported.Select(c => c.Name).Should().Equal("es-AR", "en-US");
    }

    [Theory]
    [InlineData("en-US", "en-US")]
    [InlineData("EN-gb", "en-US")]
    [InlineData("en", "en-US")]
    [InlineData("es-ES", "es-AR")]
    [InlineData("es", "es-AR")]
    [InlineData("fr-FR", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Match_MapsALanguageTagToTheSupportedCulture(string? tag, string? expected)
    {
        DisplayCulture.Match(tag)?.Name.Should().Be(expected);
        (DisplayCulture.Match(tag) is null).Should().Be(expected is null);
    }

    private static string FormatCurrencyOnNewThread(decimal amount)
    {
        string? formattedAmount = null;
        var thread = new Thread(() => formattedAmount = amount.ToString("C0"));

        thread.Start();
        thread.Join();

        return formattedAmount!;
    }
}
