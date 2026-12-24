using FluentAssertions;
using SPC.API.Services;

namespace SPC.Tests.Unit;

public sealed class PrintCultureTests
{
    [Fact]
    public void PrintsWithArgentineSpanishFormats()
    {
        PrintCulture.Culture.Name.Should().Be("es-AR");
        1234.56m.ToString("N2", PrintCulture.Culture).Should().Be("1.234,56");
        new DateTime(2026, 3, 5).ToString("dd/MM/yyyy", PrintCulture.Culture).Should().Be("05/03/2026");
    }
}
