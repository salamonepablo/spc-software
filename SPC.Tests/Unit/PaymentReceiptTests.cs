using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.API.Services;
using SPC.Shared.Formatting;
using SPC.Shared.Models;

namespace SPC.Tests.Unit;

public sealed class PaymentReceiptLayoutTests
{
    private static PaymentReceiptDetailResponse Detail(string code, PaymentMethodType type, decimal amount, string description = "") =>
        new() { PaymentMethodCode = code, PaymentMethodType = type, Amount = amount, PaymentMethodDescription = description };

    [Fact]
    public void OfficialAlwaysPrintsFixedLinesIncludingZeroRetentions()
    {
        var lines = PaymentReceiptLayout.BuildLines(ReceiptFormat.Official, [Detail("EF", PaymentMethodType.Cash, 100m)]);

        lines.Should().Equal(
            new ReceiptLine("Efectivo", 100m),
            new ReceiptLine("Transferencia", 0m),
            new ReceiptLine("Cheques Varios", 0m),
            new ReceiptLine("Retenciones", 0m));
    }

    [Fact]
    public void XPrintsItsSixFixedLinesAndGroupsByMethodCode()
    {
        var lines = PaymentReceiptLayout.BuildLines(ReceiptFormat.X,
        [
            Detail("EF", PaymentMethodType.Cash, 10m), Detail("EF", PaymentMethodType.Cash, 5m),
            Detail("TR", PaymentMethodType.Transfer, 20m), Detail("CH", PaymentMethodType.Check, 30m),
            Detail("RZ", PaymentMethodType.Barter, 40m), Detail("ME", PaymentMethodType.Barter, 50m),
            Detail("TC", PaymentMethodType.Card, 60m), Detail("TD", PaymentMethodType.Card, 7m)
        ]);

        lines.Should().Equal(
            new ReceiptLine("Efectivo", 15m),
            new ReceiptLine("Transferencia", 20m),
            new ReceiptLine("Cheques Varios", 30m),
            new ReceiptLine("Rezago", 40m),
            new ReceiptLine("Mercadería", 50m),
            new ReceiptLine("Tarjeta", 67m));
    }

    [Fact]
    public void RetentionsGoToRetencionesAndUnknownCodesFollowTheirType()
    {
        var lines = PaymentReceiptLayout.BuildLines(ReceiptFormat.Official,
        [
            Detail("RET", PaymentMethodType.Other, 12m, "Retención IIBB"),
            Detail("ZZ", PaymentMethodType.Check, 8m, "Cheque diferido"),
            Detail("QQ", PaymentMethodType.Transfer, 3m)
        ]);

        lines.Should().Equal(
            new ReceiptLine("Efectivo", 0m),
            new ReceiptLine("Transferencia", 3m),
            new ReceiptLine("Cheques Varios", 8m),
            new ReceiptLine("Retenciones", 12m));
    }

    [Fact]
    public void AmountsWithoutAFixedLineAreAppendedSoNothingIsLost()
    {
        PaymentReceiptLayout.BuildLines(ReceiptFormat.Official, [Detail("TC", PaymentMethodType.Card, 9m)])
            .Should().EndWith(new ReceiptLine("Tarjeta", 9m)).And.HaveCount(5);
        PaymentReceiptLayout.BuildLines(ReceiptFormat.X, [Detail("RET", PaymentMethodType.Other, 4m, "Retenciones")])
            .Should().EndWith(new ReceiptLine("Retenciones", 4m)).And.HaveCount(7);
    }

    [Theory]
    [InlineData("Billing", ReceiptFormat.Official)]
    [InlineData("Budget", ReceiptFormat.X)]
    public void DefaultFormatFollowsTheLine(string appliesTo, ReceiptFormat expected)
    {
        PaymentReceiptLayout.DefaultFormatFor(appliesTo).Should().Be(expected);
    }

    [Theory]
    [InlineData("Official", true, ReceiptFormat.Official)]
    [InlineData("official", true, ReceiptFormat.Official)]
    [InlineData("X", true, ReceiptFormat.X)]
    [InlineData("x", true, ReceiptFormat.X)]
    [InlineData("0", false, ReceiptFormat.Official)]
    [InlineData("Oficial2", false, ReceiptFormat.Official)]
    [InlineData("", false, ReceiptFormat.Official)]
    public void TryParseFormatAcceptsOnlyOfficialOrX(string value, bool ok, ReceiptFormat expected)
    {
        PaymentReceiptLayout.TryParseFormat(value, out var format).Should().Be(ok);
        if (ok) format.Should().Be(expected);
    }

    [Fact]
    public void WrapBreaksOnSpacesWithinTheLimit()
    {
        var text = "DOSCIENTOS SETENTA Y DOS MIL CIENTO OCHO PESOS CON 14/100";
        var lines = PaymentReceiptLayout.Wrap(text, 50);
        lines.Should().Equal("DOSCIENTOS SETENTA Y DOS MIL CIENTO OCHO PESOS CON", "14/100");
        PaymentReceiptLayout.Wrap("MIL PESOS CON 00/100", 50).Should().Equal("MIL PESOS CON 00/100");
    }

    [Theory]
    [InlineData("30708432543", "30-70843254-3")]
    [InlineData("20-12345678-9", "20-12345678-9")]
    [InlineData(" 20 12345678 9 ", "20-12345678-9")]
    [InlineData("123", "123")]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    public void TaxIdIsFormattedAsCuit(string? value, string? expected)
    {
        TaxIdFormat.Format(value).Should().Be(expected);
    }
}

public sealed class PaymentReceiptQueryServiceTests
{
    [Fact]
    public async Task BuildsReceiptDataFromPaymentCustomerBranchAndMethods()
    {
        var options = new DbContextOptionsBuilder<SPCDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new SPCDbContext(options);
        db.Branches.Add(new Branch { Id = 1, Code = "C", Name = "Central", PointOfSale = 2 });
        db.TaxConditions.Add(new TaxCondition { Id = 1, Code = "RI", Description = "Responsable Inscripto" });
        db.Customers.Add(new Customer { Id = 7, CompanyName = "Baterías Sur SRL", CUIT = "30712345678", Address = "Mitre 100", City = "Quilmes", Phone = "4200-0000", TaxConditionId = 1 });
        db.PaymentMethods.AddRange(
            new PaymentMethod { Id = 1, Code = "EF", Description = "Efectivo", Type = PaymentMethodType.Cash },
            new PaymentMethod { Id = 2, Code = "CH", Description = "Cheque", Type = PaymentMethodType.Check });
        db.Payments.Add(new Payment
        {
            Id = 30, BranchId = 1, CustomerId = 7, PaymentNumber = 6991, PaymentDate = new DateTime(2026, 10, 1),
            TotalAmount = 300m, AppliesTo = AccountLineType.Billing, AppliesToDescription = "fc a 10488",
            Details = [new PaymentDetail { LineNumber = 2, PaymentMethodId = 2, Amount = 200m }, new PaymentDetail { LineNumber = 1, PaymentMethodId = 1, Amount = 100m }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new PaymentReceiptQueryService(db);
        var receipt = await service.GetByIdAsync(30);

        receipt.Should().NotBeNull();
        receipt!.FormattedNumber.Should().Be("0002-00006991");
        receipt.PaymentDate.Should().Be(new DateTime(2026, 10, 1));
        receipt.AppliesTo.Should().Be("Billing");
        receipt.CustomerName.Should().Be("Baterías Sur SRL");
        receipt.CustomerCuit.Should().Be("30-71234567-8");
        receipt.CustomerAddress.Should().Be("Mitre 100");
        receipt.CustomerCity.Should().Be("Quilmes");
        receipt.CustomerPhone.Should().Be("4200-0000");
        receipt.CustomerTaxCondition.Should().Be("Responsable Inscripto");
        receipt.TotalAmount.Should().Be(300m);
        receipt.Notes.Should().Be("fc a 10488");
        receipt.Details.Select(detail => (detail.PaymentMethodCode, detail.PaymentMethodType, detail.Amount))
            .Should().Equal(("EF", PaymentMethodType.Cash, 100m), ("CH", PaymentMethodType.Check, 200m));
        (await service.GetByIdAsync(999)).Should().BeNull();
    }
}

public sealed class PaymentReceiptPdfServiceTests
{
    internal static PaymentReceiptResponse SampleReceipt(string appliesTo = "Billing") => new()
    {
        PaymentId = 1, PointOfSale = 2, PaymentNumber = 6991, PaymentDate = new DateTime(2026, 10, 1), AppliesTo = appliesTo,
        CustomerName = "Baterías Sur SRL", CustomerCuit = "30-71234567-8", CustomerAddress = "Mitre 100", CustomerCity = "Quilmes",
        CustomerPhone = "4200-0000", CustomerTaxCondition = "Responsable Inscripto", TotalAmount = 272108.14m, Notes = "fc a 10488",
        Details =
        [
            new() { PaymentMethodCode = "EF", PaymentMethodType = PaymentMethodType.Cash, Amount = 72108.14m },
            new() { PaymentMethodCode = "CH", PaymentMethodType = PaymentMethodType.Check, Amount = 200000m }
        ]
    };

    private static PaymentReceiptPdfService CreateService() => new(Options.Create(new CompanyPrintOptions()));

    [Fact]
    public void OfficialReceiptIsOnePageWithLegacyTexts()
    {
        var bytes = CreateService().Create(SampleReceipt(), ReceiptFormat.Official);

        PdfTextExtractor.PageCount(bytes).Should().Be(1);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("RECIBO OFICIAL").And.Contain("ORIGINAL").And.Contain("0002-00006991").And.Contain("Fecha: 01/10/2026");
        text.Should().Contain("QUILPLAC S.A.").And.Contain("Andrés Baranda 520 - CP (1878) - Quilmes").And.Contain("Pcia. Buenos Aires").And.Contain("Tel. 4257-5875");
        text.Should().Contain("C.U.I.T N° 30-70843254-3").And.Contain("Ing.Brutos N° 30-70843254-3").And.Contain("Inicio de Actividades: 11-06-2003").And.Contain("I.V.A. Responsable Inscripto");
        text.Should().Contain("Señor(es):").And.Contain("Baterías Sur SRL").And.Contain("C.U.I.T N°:").And.Contain("30-71234567-8").And.Contain("Responsable Inscripto");
        text.Should().Contain("*** www.quilplac.com ***").And.Contain("DETALLE DEL RECIBO");
        text.Should().Contain("* Efectivo:").And.Contain("$ 72.108,14").And.Contain("* Cheques Varios:").And.Contain("$ 200.000,00").And.Contain("* Retenciones:").And.Contain("$ 0,00");
        text.Should().Contain("Obs.: FC A 10488").And.Contain("TOTAL:").And.Contain("$ 272.108,14").And.Contain("RECIBIMOS PESOS:");
        text.Should().Contain("DOSCIENTOS SETENTA Y DOS MIL CIENTO OCHO PESOS CON").And.Contain("14/100");
    }

    [Theory]
    [InlineData("en-US", ReceiptFormat.Official)]
    [InlineData("de-DE", ReceiptFormat.Official)]
    [InlineData("en-US", ReceiptFormat.X)]
    [InlineData("de-DE", ReceiptFormat.X)]
    public void PrintsSpanishLabelsAndArgentineFormatsWhateverTheHostCulture(string hostCulture, ReceiptFormat format)
    {
        var receipt = SampleReceipt();
        receipt.PaymentDate = new DateTime(2026, 3, 5);
        receipt.TotalAmount = 1234.56m;
        receipt.Details = [new() { PaymentMethodCode = "EF", PaymentMethodType = PaymentMethodType.Cash, Amount = 1234.56m }];

        var text = DeliveryNotePdfTests.WithCulture(hostCulture, () => PdfTextExtractor.Extract(CreateService().Create(receipt, format)));

        text.Should().Contain(format == ReceiptFormat.Official ? "RECIBO OFICIAL" : "RECIBO X").And.Contain("Fecha: 05/03/2026");
        text.Should().Contain("$ 1.234,56").And.Contain("MIL DOSCIENTOS TREINTA Y CUATRO PESOS CON");
        text.Should().NotContain("3/5/2026").And.NotContain("05.03.2026").And.NotContain("1,234.56").And.NotContain("1234,56");
    }

    [Fact]
    public void XReceiptOmitsCompanyFiscalAndCustomerTaxData()
    {
        var bytes = CreateService().Create(SampleReceipt("Budget"), ReceiptFormat.X);

        PdfTextExtractor.PageCount(bytes).Should().Be(1);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("RECIBO X").And.Contain("0002-00006991").And.Contain("* Rezago:").And.Contain("* Mercadería:").And.Contain("* Tarjeta:");
        text.Should().NotContain("RECIBO OFICIAL").And.NotContain("QUILPLAC").And.NotContain("www.quilplac.com").And.NotContain("C.U.I.T").And.NotContain("I.V.A").And.NotContain("Retenciones");
    }
}

/// <summary>Minimal PDF text extraction for tests: concatenates Tj/TJ string operands.</summary>
internal static class PdfTextExtractor
{
    public static int PageCount(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        return document.PageCount;
    }

    public static string Extract(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        var builder = new StringBuilder();
        foreach (var page in document.Pages)
            Collect(ContentReader.ReadContent(page), builder);
        return builder.ToString();
    }

    private static void Collect(CObject item, StringBuilder builder)
    {
        switch (item)
        {
            case COperator op when op.OpCode.Name is "Tj" or "TJ" or "'" or "\"":
                foreach (var operand in op.Operands) Collect(operand, builder);
                builder.Append('\n');
                break;
            case CSequence sequence:
                foreach (var child in sequence) Collect(child, builder);
                break;
            case CString text:
                builder.Append(text.Value);
                break;
        }
    }
}
