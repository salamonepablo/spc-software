using SPC.Migration;

namespace SPC.Tests.Unit;

public class MigrationMappingTests
{
    private static readonly Dictionary<string, int> IdsByCode = new()
    {
        ["RI"] = 1, ["MO"] = 2, ["CF"] = 3, ["EX"] = 4, ["NR"] = 5, ["RN"] = 6
    };

    [Theory]
    [InlineData("RI", "RI")]
    [InlineData("CF", "CF")]
    [InlineData("MO", "MO")]
    [InlineData("EX", "EX")]
    [InlineData(" ri ", "RI")]
    public void ReadsCustomerTaxConditionFromLegacyColumn(string legacy, string expected)
    {
        var row = new Dictionary<string, string> { ["IDCliente"] = "4", ["CondicionIva"] = legacy };

        Assert.Equal(expected, LegacyConditionImportMapper.ReadTaxConditionCode(row));
    }

    [Fact]
    public void MissingOrBlankTaxConditionIsNull()
    {
        Assert.Null(LegacyConditionImportMapper.ReadTaxConditionCode(new Dictionary<string, string>()));
        Assert.Null(LegacyConditionImportMapper.ReadTaxConditionCode(new Dictionary<string, string> { ["CondicionIva"] = "" }));
    }

    [Theory]
    [InlineData("RI", 1)]
    [InlineData("M", 2)]
    [InlineData("NR", 5)]
    [InlineData("RN", 6)]
    public void ResolvesTaxConditionId(string code, int expectedId)
    {
        Assert.Equal(expectedId, LegacyConditionImportMapper.ResolveTaxConditionId(code, IdsByCode));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ZZ")]
    public void UnknownTaxConditionResolvesToNull(string? code)
    {
        Assert.Null(LegacyConditionImportMapper.ResolveTaxConditionId(code, IdsByCode));
    }

    [Theory]
    [InlineData("1 - Contado")]
    [InlineData("2 - Cuenta Corriente")]
    [InlineData("5 - E-Cheque 30 Días")]
    public void ReadsInvoiceSalesCondition(string legacy)
    {
        var row = new Dictionary<string, string> { ["CondicionVenta"] = legacy + " " };

        Assert.Equal(legacy, LegacyConditionImportMapper.ReadSalesCondition(row));
    }

    [Fact]
    public void BlankSalesConditionIsNullAndLongOnesAreTruncatedTo50()
    {
        Assert.Null(LegacyConditionImportMapper.ReadSalesCondition(new Dictionary<string, string> { ["CondicionVenta"] = " " }));
        var result = LegacyConditionImportMapper.ReadSalesCondition(new Dictionary<string, string> { ["CondicionVenta"] = new string('x', 80) });
        Assert.Equal(50, result!.Length);
    }
}
