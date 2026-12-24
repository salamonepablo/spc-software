using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// S8: voiding an Invoice, Debit Note or Quote with active payment allocations is blocked.
/// </summary>
public class AllocatedDocumentVoidTests : IClassFixture<SPCWebApplicationFactory>, IDisposable
{
    private const string BlockedMessage = "No se puede anular: el comprobante tiene pagos imputados. Desimpute los pagos primero.";
    private static long _nextDocumentNumber = 970000;

    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public AllocatedDocumentVoidTests(SPCWebApplicationFactory factory)
    {
        // Dual line enabled so Budget payments can be allocated to Quotes.
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Licensing:Features:DualLineCurrentAccount"] = "true"
                })));
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Theory]
    [InlineData("Invoice")]
    [InlineData("DebitNote")]
    [InlineData("Quote")]
    public async Task Void_DocumentWithActiveAllocation_IsRejected_AndChangesNothing(string kind)
    {
        var documentId = await SeedDocumentAsync(kind, total: 100m);
        await CreateAllocatedPaymentAsync($"void-blocked-{kind}", kind, documentId, 40m);
        var before = await SnapshotAsync();

        var response = await VoidAsync(kind, documentId);

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("error").GetString().Should().Be(BlockedMessage);
        json.RootElement.GetProperty("code").GetString().Should().Be("payments.document_has_active_allocations");
        (await IsVoidedAsync(kind, documentId)).Should().BeFalse();
        (await SnapshotAsync()).Should().Be(before);
        var settlement = await GetReceivableAsync(kind, documentId);
        settlement.IsVoided.Should().BeFalse();
        settlement.Allocated.Should().Be(40m);
    }

    [Theory]
    [InlineData("Invoice")]
    [InlineData("DebitNote")]
    [InlineData("Quote")]
    public async Task Void_DocumentAfterAllocationReversed_Succeeds(string kind)
    {
        var documentId = await SeedDocumentAsync(kind, total: 100m);
        var payment = await CreateAllocatedPaymentAsync($"void-reversed-{kind}", kind, documentId, 40m);
        var reverse = await _client.PostAsJsonAsync(
            $"/api/payments/{payment.Id}/allocations/{payment.Allocations.Single().Id}/reverse",
            new ReversePaymentAllocationRequest { Reason = "Desimputar para anular" });
        reverse.StatusCode.Should().Be(HttpStatusCode.OK, await reverse.Content.ReadAsStringAsync());
        var before = await SnapshotAsync();

        var response = await VoidAsync(kind, documentId);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await IsVoidedAsync(kind, documentId)).Should().BeTrue();
        (await SnapshotAsync()).Should().Be(before with { Movements = before.Movements + 1 });
    }

    [Theory]
    [InlineData("Invoice")]
    [InlineData("DebitNote")]
    [InlineData("Quote")]
    public async Task Void_DocumentWithoutAllocations_KeepsCurrentBehavior(string kind)
    {
        var documentId = await SeedDocumentAsync(kind, total: 100m);
        var before = await SnapshotAsync();

        var response = await VoidAsync(kind, documentId);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await IsVoidedAsync(kind, documentId)).Should().BeTrue();
        (await SnapshotAsync()).Should().Be(before with { Movements = before.Movements + 1 });

        var replay = await VoidAsync(kind, documentId);
        replay.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SnapshotAsync()).Should().Be(before with { Movements = before.Movements + 1 });
    }

    private Task<HttpResponseMessage> VoidAsync(string kind, int documentId) => kind switch
    {
        "Invoice" => _client.PostAsJsonAsync($"/api/invoices/{documentId}/anular", new { Motivo = "Error de carga" }),
        "DebitNote" => _client.PostAsJsonAsync($"/api/notas-debito/{documentId}/anular", new { Reason = "Error de carga" }),
        "Quote" => _client.PostAsJsonAsync($"/api/quotes/{documentId}/anular", new { Reason = "Error de carga" }),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private async Task<PaymentDetailResponse> CreateAllocatedPaymentAsync(string idempotencyKey, string kind, int documentId, decimal amount)
    {
        var request = new CreatePaymentRequest
        {
            CustomerId = 1,
            BranchId = 1,
            PaymentDate = new DateTime(2026, 6, 15),
            AppliesTo = kind == "Quote" ? "Budget" : "Billing",
            Details = [new CreatePaymentDetailRequest { PaymentMethodId = 1, Amount = amount }],
            Allocations = [new CreatePaymentAllocationRequest { DocumentKind = kind, DocumentId = documentId, Amount = amount }]
        };
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/payments") { Content = JsonContent.Create(request) };
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        var response = await _client.SendAsync(message);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
    }

    private async Task<ReceivableDocumentResponse> GetReceivableAsync(string kind, int id)
    {
        var response = await _client.GetAsync($"/api/receivables/{kind}/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReceivableDocumentResponse>())!;
    }

    private async Task<bool> IsVoidedAsync(string kind, int documentId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        return kind switch
        {
            "Invoice" => (await db.Invoices.AsNoTracking().SingleAsync(item => item.Id == documentId)).IsVoided,
            "DebitNote" => (await db.DebitNotes.AsNoTracking().SingleAsync(item => item.Id == documentId)).IsVoided,
            "Quote" => (await db.Quotes.AsNoTracking().SingleAsync(item => item.Id == documentId)).IsVoided,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    private async Task<StateSnapshot> SnapshotAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        return new StateSnapshot(
            await db.PaymentAllocations.CountAsync(),
            await db.PaymentAllocations.CountAsync(allocation => allocation.IsReversed),
            await db.CurrentAccountMovements.CountAsync());
    }

    private static long NextNumber() => Interlocked.Increment(ref _nextDocumentNumber);

    private async Task<int> SeedDocumentAsync(string kind, decimal total)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        switch (kind)
        {
            case "Invoice":
                var invoice = new Invoice
                {
                    BranchId = 1, InvoiceType = "A", PointOfSale = 2, InvoiceNumber = NextNumber(),
                    InvoiceDate = new DateTime(2026, 5, 1), CustomerId = 1, Subtotal = total, Total = total
                };
                db.Invoices.Add(invoice);
                await db.SaveChangesAsync();
                return invoice.Id;
            case "DebitNote":
                var debitNote = new DebitNote
                {
                    BranchId = 1, VoucherType = VoucherType.DebitNoteA, PointOfSale = 2, DebitNoteNumber = NextNumber(),
                    DebitNoteDate = new DateTime(2026, 5, 1), CustomerId = 1, Subtotal = total, Total = total
                };
                db.DebitNotes.Add(debitNote);
                await db.SaveChangesAsync();
                return debitNote.Id;
            case "Quote":
                var quote = new Quote
                {
                    BranchId = 1, QuoteNumber = NextNumber(), QuoteDate = new DateTime(2026, 5, 1),
                    CustomerId = 1, Subtotal = total, Total = total
                };
                db.Quotes.Add(quote);
                await db.SaveChangesAsync();
                return quote.Id;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private sealed record StateSnapshot(int Allocations, int ReversedAllocations, int Movements);
}
