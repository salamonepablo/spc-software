using FluentAssertions;
using SPC.Shared.Formatting;

namespace SPC.Tests.Unit;

public sealed class SpanishAmountInWordsTests
{
    [Theory]
    [InlineData(0, "cero")]
    [InlineData(1, "uno")]
    [InlineData(15, "quince")]
    [InlineData(16, "dieciséis")]
    [InlineData(20, "veinte")]
    [InlineData(21, "veintiuno")]
    [InlineData(22, "veintidós")]
    [InlineData(29, "veintinueve")]
    [InlineData(30, "treinta")]
    [InlineData(31, "treinta y uno")]
    [InlineData(100, "cien")]
    [InlineData(101, "ciento uno")]
    [InlineData(500, "quinientos")]
    [InlineData(700, "setecientos")]
    [InlineData(900, "novecientos")]
    [InlineData(999, "novecientos noventa y nueve")]
    [InlineData(1000, "mil")]
    [InlineData(1001, "mil uno")]
    [InlineData(2000, "dos mil")]
    [InlineData(21000, "veintiún mil")]
    [InlineData(100000, "cien mil")]
    [InlineData(1000000, "un millón")]
    [InlineData(2000000, "dos millones")]
    [InlineData(21500300, "veintiún millones quinientos mil trescientos")]
    public void NumberToWordsUsesCorrectSpanish(long number, string expected)
    {
        SpanishAmountInWords.NumberToWords(number).Should().Be(expected);
    }

    [Theory]
    [InlineData("0", "cero pesos con 00/100")]
    [InlineData("1000", "mil pesos con 00/100")]
    [InlineData("300000.00", "trescientos mil pesos con 00/100")]
    [InlineData("272108.14", "doscientos setenta y dos mil ciento ocho pesos con 14/100")]
    [InlineData("1500000.5", "un millón quinientos mil pesos con 50/100")]
    [InlineData("99.995", "cien pesos con 00/100")]
    public void FormatAddsPesosAndCents(string amount, string expected)
    {
        SpanishAmountInWords.Format(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);
    }
}
