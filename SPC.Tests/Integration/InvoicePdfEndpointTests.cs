using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;
using SPC.Tests.Unit;

namespace SPC.Tests.Integration;

public sealed class InvoicePdfEndpointTests : IClassFixture<SPCWebApplicationFactory>
{
    private static long _nextNumber = 91000;

    private readonly SPCWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public InvoicePdfEndpointTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("/api/invoices")]
    [InlineData("/api/facturas")]
    public async Task InlinePdfIsReturnedForAnInvoiceWithCae(string prefix)
    {
        var (id, number) = await SeedInvoiceAsync("71234567890123");

        var response = await _client.GetAsync($"{prefix}/{id}/pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("inline");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("FACTURA").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain($"0003-{number:00000000}")
            .And.Contain("C.A.E: 71234567890123").And.Contain("1.234,56").And.Contain("Producto de prueba");
    }

    [Fact]
    public async Task DownloadIsAnAttachmentNamedAfterTheInvoice()
    {
        var (id, number) = await SeedInvoiceAsync("71234567890123");

        var response = await _client.GetAsync($"/api/facturas/{id}/pdf/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileName.Should().Be($"factura-A-0003-{number:00000000}.pdf");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task InvoiceWithoutCaeReturnsConflictWithTheCodedError(string? cae)
    {
        var (id, _) = await SeedInvoiceAsync(cae);

        foreach (var url in new[] { $"/api/invoices/{id}/pdf", $"/api/facturas/{id}/pdf/download" })
        {
            var response = await _client.GetAsync(url);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("error").GetString().Should().Be("No se puede imprimir la factura: no tiene CAE.");
            json.RootElement.GetProperty("code").GetString().Should().Be("invoices.print_requires_cae");
        }
    }

    [Theory]
    [InlineData("/api/invoices/987654/pdf")]
    [InlineData("/api/facturas/987654/pdf/download")]
    public async Task MissingInvoiceReturnsNotFound(string url)
    {
        (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/api/invoices/1/pdf")]
    [InlineData("/api/facturas/1/pdf/download")]
    public async Task AnonymousRequestIsUnauthorized(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuthenticationHandler.AnonymousHeader, "true");

        (await _client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<(int Id, long Number)> SeedInvoiceAsync(string? cae)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var number = Interlocked.Increment(ref _nextNumber);
        var product = new Product { Code = $"PDF{number}", Description = "Producto de prueba", CategoryId = 1, UnitOfMeasureId = 1 };
        var invoice = new Invoice
        {
            BranchId = 1, InvoiceType = "A", PointOfSale = 3, InvoiceNumber = number, InvoiceDate = new DateTime(2026, 3, 5), CustomerId = 1,
            Subtotal = 1020m, VATPercent = 21m, VATAmount = 214.20m, Total = 1234.56m, SalesCondition = "Contado",
            CAE = cae, CAEExpirationDate = cae is null ? null : new DateTime(2027, 1, 3),
            Details = [new InvoiceDetail { ItemNumber = 1, Product = product, Quantity = 2m, UnitPrice = 510m, Subtotal = 1020m }]
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return (invoice.Id, number);
    }
}
