using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;
using SPC.Tests.Unit;

namespace SPC.Tests.Integration;

public sealed class NotesAndQuotePdfEndpointTests : IClassFixture<SPCWebApplicationFactory>
{
    private static long _nextNumber = 92000;

    private readonly SPCWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public NotesAndQuotePdfEndpointTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreditNoteWithCaeReturnsInlinePdfReferencingTheInvoice()
    {
        var (id, number, invoiceNumber) = await SeedCreditNoteAsync("71234567890123");

        var response = await _client.GetAsync($"/api/notas-credito/{id}/pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("inline");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("NOTA DE CREDITO").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain("Código 03")
            .And.Contain($"0003-{number:00000000}").And.Contain("Factura:").And.Contain($"A 0003-{invoiceNumber:00000000}")
            .And.Contain("C.A.E: 71234567890123").And.Contain("1.234,56").And.Contain("Producto de prueba");
    }

    [Fact]
    public async Task CreditNoteDownloadIsAnAttachmentNamedAfterTheNote()
    {
        var (id, number, _) = await SeedCreditNoteAsync("71234567890123");

        var response = await _client.GetAsync($"/api/notas-credito/{id}/pdf/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileName.Should().Be($"nota-credito-A-0003-{number:00000000}.pdf");
    }

    [Fact]
    public async Task DebitNoteWithCaeReturnsInlinePdfAndDownload()
    {
        var (id, number) = await SeedDebitNoteAsync("71234567890123");

        var inline = await _client.GetAsync($"/api/notas-debito/{id}/pdf");
        var download = await _client.GetAsync($"/api/notas-debito/{id}/pdf/download");

        inline.StatusCode.Should().Be(HttpStatusCode.OK);
        inline.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var text = PdfTextExtractor.Extract(await inline.Content.ReadAsByteArrayAsync());
        text.Should().Contain("NOTA DE DEBITO").And.Contain("Código 07").And.Contain($"0003-{number:00000000}").And.Contain("C.A.E: 71234567890123")
            .And.Contain("IVA Contenido: $ 214,20").And.Contain("DUPLICADO");
        download.Content.Headers.ContentDisposition!.FileName.Should().Be($"nota-debito-B-0003-{number:00000000}.pdf");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task NotesWithoutCaeReturnConflictWithTheCodedError(string? cae)
    {
        var (creditId, _, _) = await SeedCreditNoteAsync(cae);
        var (debitId, _) = await SeedDebitNoteAsync(cae);

        await AssertConflictAsync($"/api/notas-credito/{creditId}/pdf", "No se puede imprimir la nota de crédito: no tiene CAE.", "credit_notes.print_requires_cae");
        await AssertConflictAsync($"/api/notas-credito/{creditId}/pdf/download", "No se puede imprimir la nota de crédito: no tiene CAE.", "credit_notes.print_requires_cae");
        await AssertConflictAsync($"/api/notas-debito/{debitId}/pdf", "No se puede imprimir la nota de débito: no tiene CAE.", "debit_notes.print_requires_cae");
        await AssertConflictAsync($"/api/notas-debito/{debitId}/pdf/download", "No se puede imprimir la nota de débito: no tiene CAE.", "debit_notes.print_requires_cae");
    }

    [Theory]
    [InlineData("/api/quotes")]
    [InlineData("/api/presupuestos")]
    public async Task QuoteIsPrintableWithoutCae(string prefix)
    {
        var (id, number) = await SeedQuoteAsync();

        var response = await _client.GetAsync($"{prefix}/{id}/pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("inline");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        PdfTextExtractor.PageCount(bytes).Should().Be(2);
        var text = PdfTextExtractor.Extract(bytes);
        text.Should().Contain("PRESUPUESTO").And.Contain("ORIGINAL").And.Contain("DUPLICADO").And.Contain($"{number:00000000}")
            .And.Contain("Producto de prueba").And.Contain("4.000,00").And.NotContain("C.A.E");
    }

    [Fact]
    public async Task QuoteDownloadIsAnAttachmentNamedAfterTheQuote()
    {
        var (id, number) = await SeedQuoteAsync();

        var response = await _client.GetAsync($"/api/presupuestos/{id}/pdf/download");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileName.Should().Be($"presupuesto-{number:00000000}.pdf");
    }

    [Theory]
    [InlineData("/api/notas-credito/987654/pdf", "credit_notes.not_found")]
    [InlineData("/api/notas-credito/987654/pdf/download", "credit_notes.not_found")]
    [InlineData("/api/notas-debito/987654/pdf", "debit_notes.not_found")]
    [InlineData("/api/notas-debito/987654/pdf/download", "debit_notes.not_found")]
    [InlineData("/api/quotes/987654/pdf", "quotes.not_found")]
    [InlineData("/api/presupuestos/987654/pdf/download", "quotes.not_found")]
    public async Task MissingDocumentReturnsNotFoundWithItsCode(string url, string code)
    {
        var response = await _client.GetAsync(url);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("code").GetString().Should().Be(code);
    }

    [Theory]
    [InlineData("/api/notas-credito/1/pdf")]
    [InlineData("/api/notas-credito/1/pdf/download")]
    [InlineData("/api/notas-debito/1/pdf")]
    [InlineData("/api/notas-debito/1/pdf/download")]
    [InlineData("/api/quotes/1/pdf")]
    [InlineData("/api/presupuestos/1/pdf/download")]
    public async Task AnonymousRequestIsUnauthorized(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuthenticationHandler.AnonymousHeader, "true");

        (await _client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task AssertConflictAsync(string url, string message, string code)
    {
        var response = await _client.GetAsync(url);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("error").GetString().Should().Be(message);
        json.RootElement.GetProperty("code").GetString().Should().Be(code);
    }

    private static Product NewProduct(long number) =>
        new() { Code = $"NQP{number}", Description = "Producto de prueba", CategoryId = 1, UnitOfMeasureId = 1 };

    private async Task<(int Id, long Number, long InvoiceNumber)> SeedCreditNoteAsync(string? cae)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var number = Interlocked.Increment(ref _nextNumber);
        var invoice = new Invoice
        {
            BranchId = 1, InvoiceType = "A", PointOfSale = 3, InvoiceNumber = number, InvoiceDate = new DateTime(2026, 3, 1), CustomerId = 1,
            Subtotal = 1020m, VATPercent = 21m, VATAmount = 214.20m, Total = 1234.56m
        };
        var note = new CreditNote
        {
            BranchId = 1, VoucherType = VoucherType.CreditNoteA, PointOfSale = 3, CreditNoteNumber = number, CreditNoteDate = new DateTime(2026, 3, 5), CustomerId = 1,
            Subtotal = 1020m, VATPercent = 21m, VATAmount = 214.20m, Total = 1234.56m, SalesCondition = "Contado",
            CAE = cae, CAEExpirationDate = cae is null ? null : new DateTime(2027, 1, 3), Invoice = invoice,
            Details = [new CreditNoteDetail { ItemNumber = 1, Product = NewProduct(number), Quantity = 2m, UnitPrice = 510m, Subtotal = 1020m }]
        };
        db.CreditNotes.Add(note);
        await db.SaveChangesAsync();
        return (note.Id, number, number);
    }

    private async Task<(int Id, long Number)> SeedDebitNoteAsync(string? cae)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var number = Interlocked.Increment(ref _nextNumber);
        var note = new DebitNote
        {
            BranchId = 1, VoucherType = VoucherType.DebitNoteB, PointOfSale = 3, DebitNoteNumber = number, DebitNoteDate = new DateTime(2026, 3, 5), CustomerId = 1,
            Subtotal = 1020m, VATPercent = 21m, VATAmount = 214.20m, Total = 1234.56m, SalesCondition = "Contado",
            CAE = cae, CAEExpirationDate = cae is null ? null : new DateTime(2027, 1, 3),
            Details = [new DebitNoteDetail { ItemNumber = 1, Product = NewProduct(number), Quantity = 2m, UnitPrice = 510m, Subtotal = 1020m }]
        };
        db.DebitNotes.Add(note);
        await db.SaveChangesAsync();
        return (note.Id, number);
    }

    private async Task<(int Id, long Number)> SeedQuoteAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var number = Interlocked.Increment(ref _nextNumber);
        var quote = new Quote
        {
            BranchId = 1, QuoteNumber = number, QuoteDate = new DateTime(2026, 3, 5), CustomerId = 1, Subtotal = 4000m, Total = 4000m,
            Details = [new QuoteDetail { ItemNumber = 1, Product = NewProduct(number), Quantity = 2m, UnitPrice = 2000m, Subtotal = 4000m, UnitOfMeasure = "UN" }]
        };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        return (quote.Id, number);
    }
}
