using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;
using SPC.Tests.Unit;

namespace SPC.Tests.Integration;

public sealed class PaymentReceiptPdfEndpointsTests : IClassFixture<SPCWebApplicationFactory>
{
    private readonly SPCWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public PaymentReceiptPdfEndpointsTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("/api/payments")]
    [InlineData("/api/pagos")]
    public async Task InlinePdfDefaultsToTheLineFormat(string prefix)
    {
        var billingId = await SeedPaymentAsync(AccountLineType.Billing, 6991);
        var budgetId = await SeedPaymentAsync(AccountLineType.Budget, 6992);

        var billing = await _client.GetAsync($"{prefix}/{billingId}/receipt/pdf");
        billing.StatusCode.Should().Be(HttpStatusCode.OK);
        billing.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        billing.Content.Headers.ContentDisposition!.DispositionType.Should().Be("inline");
        var billingText = PdfTextExtractor.Extract(await billing.Content.ReadAsByteArrayAsync());
        billingText.Should().Contain("RECIBO OFICIAL").And.Contain("0002-00006991");

        var budget = await _client.GetAsync($"{prefix}/{budgetId}/receipt/pdf");
        budget.StatusCode.Should().Be(HttpStatusCode.OK);
        PdfTextExtractor.Extract(await budget.Content.ReadAsByteArrayAsync()).Should().Contain("RECIBO X").And.NotContain("RECIBO OFICIAL");
    }

    [Fact]
    public async Task FormatQueryOverridesTheDefaultAndDownloadIsAnAttachment()
    {
        var id = await SeedPaymentAsync(AccountLineType.Billing, 6993);

        var inline = await _client.GetAsync($"/api/payments/{id}/receipt/pdf?format=X");
        inline.StatusCode.Should().Be(HttpStatusCode.OK);
        PdfTextExtractor.Extract(await inline.Content.ReadAsByteArrayAsync()).Should().Contain("RECIBO X");

        var download = await _client.GetAsync($"/api/pagos/{id}/receipt/pdf/download?format=Official");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        download.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        download.Content.Headers.ContentDisposition.FileName.Should().Be("recibo-0002-00006993.pdf");
        PdfTextExtractor.PageCount(await download.Content.ReadAsByteArrayAsync()).Should().Be(1);
    }

    [Theory]
    [InlineData("/api/payments/987654/receipt/pdf")]
    [InlineData("/api/pagos/987654/receipt/pdf/download")]
    public async Task MissingPaymentReturnsNotFound(string url)
    {
        (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/receipt/pdf?format=Z")]
    [InlineData("/receipt/pdf/download?format=1")]
    public async Task InvalidFormatReturnsBadRequest(string suffix)
    {
        var id = await SeedPaymentAsync(AccountLineType.Billing, 6994);
        (await _client.GetAsync($"/api/payments/{id}{suffix}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<int> SeedPaymentAsync(AccountLineType line, long number)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var payment = new Payment
        {
            BranchId = 1, CustomerId = 1, PaymentNumber = number, PaymentDate = new DateTime(2026, 10, 1),
            TotalAmount = 1000m, AppliesTo = line,
            Details = [new PaymentDetail { LineNumber = 1, PaymentMethodId = 1, Amount = 1000m }]
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        return payment.Id;
    }
}
