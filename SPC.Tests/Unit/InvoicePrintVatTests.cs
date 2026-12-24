using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SPC.API.Data;
using SPC.API.Services;
using SPC.API.Services.FiscalDocumentPdf;
using SPC.Shared.Models;

namespace SPC.Tests.Unit;

/// <summary>Invoice print mapping from stored data: migrated invoices A keep the VAT in IncludedVAT (L10).</summary>
public sealed class InvoicePrintVatTests
{
    private static async Task<FiscalDocumentData> PrintDataAsync(
        string letter, decimal vatAmount, decimal includedVat, int pointOfSale = 2, int taxConditionId = 1)
    {
        var options = new DbContextOptionsBuilder<SPCDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new SPCDbContext(options);
        await db.Database.EnsureCreatedAsync(); // applies the seeded tax conditions
        db.Customers.Add(new Customer { Id = 10, CompanyName = "Cliente Migrado", CUIT = "30712345678", TaxConditionId = taxConditionId });
        db.Invoices.Add(new Invoice
        {
            Id = 1, InvoiceType = letter, PointOfSale = pointOfSale, InvoiceNumber = 10488, InvoiceDate = new DateTime(2026, 3, 5),
            CustomerId = 10, Subtotal = 4091100m, VATPercent = 21m, VATAmount = vatAmount, IncludedVAT = includedVat,
            Total = 4950231m, CAE = "70417054367476", CAEExpirationDate = new DateTime(2026, 3, 15)
        });
        await db.SaveChangesAsync();
        var data = await new InvoicePrintQueryService(db).GetByIdAsync(1);
        return data!;
    }

    private static string PrintedText(FiscalDocumentData data) =>
        PdfTextExtractor.Extract(new InvoicePdfService(Options.Create(new CompanyPrintOptions())).Create(data));

    [Fact]
    public async Task InvoiceAWithVatAmountZeroPrintsTheIncludedVatAsTheVat()
    {
        var data = await PrintDataAsync("A", vatAmount: 0m, includedVat: 859131m);

        var text = PrintedText(data);
        text.Should().Contain("I.V.A. 21%:").And.Contain("859.131,00");
        data.Totals.VatAmount.Should().Be(859131m);
    }

    [Fact]
    public async Task InvoiceAWithVatAmountKeepsTheStoredVatAmount()
    {
        var data = await PrintDataAsync("A", vatAmount: 100m, includedVat: 859131m);

        data.Totals.VatAmount.Should().Be(100m);
        PrintedText(data).Should().Contain("100,00").And.NotContain("859.131,00");
    }

    [Fact]
    public async Task InvoiceBStillPrintsIncludedVatAsIvaContenido()
    {
        var data = await PrintDataAsync("B", vatAmount: 0m, includedVat: 859131m);

        data.Totals.IncludedVat.Should().Be(859131m);
        PrintedText(data).Should().Contain("IVA Contenido: $ 859.131,00").And.NotContain("I.V.A. 21%:");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public async Task PrintedNumberAndQrPointOfSaleComeFromTheDocumentPointOfSale(int pointOfSale)
    {
        var data = await PrintDataAsync("A", 100m, 0m, pointOfSale);

        var pages = FiscalDocumentLayout.Build(data, new CompanyPrintOptions());
        pages[0].Elements.OfType<TextElement>().Should().Contain(text => text.Text == $"N°: {pointOfSale:0000}-00010488");
        var qr = pages[0].Elements.OfType<QrElement>().Single();
        using var json = JsonDocument.Parse(AfipQrPayload.DecodeJson(qr.Url));
        json.RootElement.GetProperty("ptoVta").GetInt32().Should().Be(pointOfSale);
    }

    [Fact]
    public async Task MonotributoCustomerFromTheStoredTaxConditionGetsTheLegend()
    {
        var data = await PrintDataAsync("A", 100m, 0m, taxConditionId: 2);

        data.Customer.IsMonotributo.Should().BeTrue();
        PrintedText(data).Should().Contain("Ley Nº 27.618");
    }

    [Fact]
    public async Task ResponsableInscriptoCustomerGetsNoLegend()
    {
        var data = await PrintDataAsync("A", 100m, 0m, taxConditionId: 1);

        PrintedText(data).Should().NotContain("27.618");
    }
}
