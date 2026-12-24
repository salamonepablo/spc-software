using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// S1 (polish): receivable and allocation responses carry a stable document type code and the structured parts of the
/// document number next to the unchanged Spanish description, so the Web can name the document in the user's language.
/// </summary>
public class DocumentTypeNamesTests : IClassFixture<SPCWebApplicationFactory>
{
    private static long _nextDocumentNumber = 880000;

    private readonly HttpClient _client;
    private readonly SPCWebApplicationFactory _factory;

    public DocumentTypeNamesTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetReceivable_Invoice_ReturnsCodeLetterPointOfSaleAndNumberWithUnchangedDescription()
    {
        var invoice = await SeedAsync(new Invoice
        {
            BranchId = 1, InvoiceType = "B", PointOfSale = 2, InvoiceNumber = NextNumber(), InvoiceDate = new DateTime(2026, 5, 1),
            CustomerId = 1, Subtotal = 10m, Total = 10m
        });

        var document = await GetReceivableAsync("Invoice", invoice.Id);

        document.Description.Should().Be($"Factura B 0002-{invoice.InvoiceNumber:D8}");
        document.DocumentTypeCode.Should().Be("invoice");
        document.DocumentLetter.Should().Be("B");
        document.PointOfSale.Should().Be(2);
        document.Number.Should().Be(invoice.InvoiceNumber);
    }

    [Fact]
    public async Task GetReceivable_DebitNote_ReturnsCodeLetterPointOfSaleAndNumber()
    {
        var note = await SeedAsync(new DebitNote
        {
            BranchId = 1, VoucherType = VoucherType.DebitNoteA, PointOfSale = 2, DebitNoteNumber = NextNumber(),
            DebitNoteDate = new DateTime(2026, 5, 1), CustomerId = 1, Subtotal = 10m, Total = 10m
        });

        var document = await GetReceivableAsync("DebitNote", note.Id);

        document.Description.Should().Be($"Nota de Débito A 0002-{note.DebitNoteNumber:D8}");
        document.DocumentTypeCode.Should().Be("debit_note");
        document.DocumentLetter.Should().Be("A");
        document.PointOfSale.Should().Be(2);
        document.Number.Should().Be(note.DebitNoteNumber);
    }

    [Fact]
    public async Task GetReceivable_Quote_ReturnsCodeAndNumberWithoutLetterNorPointOfSale()
    {
        var quote = await SeedAsync(new Quote
        {
            BranchId = 1, QuoteNumber = NextNumber(), QuoteDate = new DateTime(2026, 5, 1), CustomerId = 1, Subtotal = 10m, Total = 10m
        });

        var document = await GetReceivableAsync("Quote", quote.Id);

        document.Description.Should().Be($"Presupuesto {quote.QuoteNumber}");
        document.DocumentTypeCode.Should().Be("quote");
        document.DocumentLetter.Should().BeNull();
        document.PointOfSale.Should().BeNull();
        document.Number.Should().Be(quote.QuoteNumber);
    }

    [Fact]
    public async Task GetReceivable_InternalDebitNote_ReturnsCodeLetterAndNumber()
    {
        var note = await SeedAsync(new InternalDebitNote
        {
            BranchId = 1, VoucherType = VoucherType.DebitNoteB, InternalDebitNumber = NextNumber(), DebitDate = new DateTime(2026, 5, 1),
            CustomerId = 1, Subtotal = 10m, Total = 10m
        });

        var document = await GetReceivableAsync("InternalDebitNote", note.Id);

        document.Description.Should().Be($"NDI B {note.InternalDebitNumber}");
        document.DocumentTypeCode.Should().Be("internal_debit_note");
        document.DocumentLetter.Should().Be("B");
        document.PointOfSale.Should().BeNull();
        document.Number.Should().Be(note.InternalDebitNumber);
    }

    [Fact]
    public async Task PaymentDetail_Allocations_CarryTheDocumentTypeCodeAndParts()
    {
        var invoice = await SeedAsync(new Invoice
        {
            BranchId = 1, InvoiceType = "A", PointOfSale = 2, InvoiceNumber = NextNumber(), InvoiceDate = new DateTime(2026, 5, 1),
            CustomerId = 1, Subtotal = 100m, Total = 100m
        });
        var request = new CreatePaymentRequest
        {
            CustomerId = 1, BranchId = 1, PaymentDate = new DateTime(2026, 6, 15), AppliesTo = "Billing",
            Details = [new CreatePaymentDetailRequest { PaymentMethodId = 1, Amount = 100m }],
            Allocations = [new CreatePaymentAllocationRequest { DocumentKind = "Invoice", DocumentId = invoice.Id, Amount = 100m }]
        };
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/payments") { Content = JsonContent.Create(request) };
        message.Headers.Add("Idempotency-Key", "doc-type-names-l1");

        var response = await _client.SendAsync(message);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        var detail = (await _client.GetFromJsonAsync<PaymentDetailResponse>($"/api/payments/{created.PaymentNumber}?branchId=1"))!;
        foreach (var payment in new[] { created, detail })
        {
            var allocation = payment.Allocations.Should().ContainSingle().Subject;
            allocation.DocumentDescription.Should().Be($"Factura A 0002-{invoice.InvoiceNumber:D8}");
            allocation.DocumentTypeCode.Should().Be("invoice");
            allocation.DocumentLetter.Should().Be("A");
            allocation.PointOfSale.Should().Be(2);
            allocation.Number.Should().Be(invoice.InvoiceNumber);
        }
    }

    private async Task<ReceivableDocumentResponse> GetReceivableAsync(string kind, int id)
    {
        var response = await _client.GetAsync($"/api/receivables/{kind}/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReceivableDocumentResponse>())!;
    }

    private static long NextNumber() => Interlocked.Increment(ref _nextDocumentNumber);

    private async Task<T> SeedAsync<T>(T entity) where T : class
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }
}
