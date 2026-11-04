using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Contracts.CreditNotes;
using SPC.API.Contracts.DebitNotes;
using SPC.API.Contracts.DeliveryNotes;
using SPC.API.Contracts.Invoices;
using SPC.API.Contracts.Payments;
using SPC.API.Contracts.Quotes;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Audit trail (S6): create, void, allocate and reverse store the acting user (id + user name) and a UTC timestamp.
/// Audit fields are not exposed by the API, so stored records are read through the factory's DbContext.
/// </summary>
public class AuditTrailTests : IClassFixture<SPCWebApplicationFactory>
{
    private static readonly TestUser Creator = new("user-creator-id", "ana.ventas", Roles.Ventas);
    private static readonly TestUser Voider = new("user-voider-id", "beto.admin", Roles.Admin);
    private static readonly TestUser Third = new("user-third-id", "carla.ventas", Roles.Ventas);
    private static readonly TestUser Reader = new("user-reader-id", "dani.consulta", Roles.Consulta);

    private static long _nextDocumentNumber = 770000;

    private readonly HttpClient _client;
    private readonly SPCWebApplicationFactory _factory;

    public AuditTrailTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // ---------- Payments ----------

    [Fact]
    public async Task CreatePayment_RecordsCreator_AndAllocationsAtCreationRecordAllocator()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var window = AuditWindow.Start();

        var payment = await CreatePaymentAsync(Creator, "audit-pay-create", 100m, Allocation(invoice.Id, 60m));

        window.End();
        var stored = await LoadPaymentAsync(payment.Id);
        stored.CreatedByUserId.Should().Be(Creator.Id);
        stored.CreatedByUserName.Should().Be(Creator.Name);
        window.AssertContains(stored.CreatedAtUtc);
        stored.VoidedByUserId.Should().BeNull();
        stored.VoidedByUserName.Should().BeNull();
        stored.VoidedAtUtc.Should().BeNull();

        var allocation = stored.Allocations.Should().ContainSingle().Subject;
        allocation.AllocatedByUserId.Should().Be(Creator.Id);
        allocation.AllocatedByUserName.Should().Be(Creator.Name);
        window.AssertContains(allocation.AllocatedAtUtc);
        allocation.AllocatedAt.Should().Be(new DateTime(2026, 6, 15));
        allocation.ReversedByUserId.Should().BeNull();
        allocation.ReversedByUserName.Should().BeNull();
        allocation.ReversedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task VoidPayment_ByOtherUser_RecordsVoider_KeepsCreator_AndReleasedAllocationsRecordVoiderAsReverser()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var payment = await CreatePaymentAsync(Creator, "audit-pay-void", 100m, Allocation(invoice.Id, 40m));
        var window = AuditWindow.Start();

        var response = await SendAsync(Voider, HttpMethod.Post, $"/api/payments/{payment.Id}/anular", new VoidPaymentRequest { Reason = "Error de carga" });

        window.End();
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var stored = await LoadPaymentAsync(payment.Id);
        stored.CreatedByUserId.Should().Be(Creator.Id);
        stored.CreatedByUserName.Should().Be(Creator.Name);
        stored.VoidedByUserId.Should().Be(Voider.Id);
        stored.VoidedByUserName.Should().Be(Voider.Name);
        window.AssertContains(stored.VoidedAtUtc);

        var allocation = stored.Allocations.Should().ContainSingle().Subject;
        allocation.IsReversed.Should().BeTrue();
        allocation.ReversalReason.Should().Be("Anulación del pago");
        allocation.AllocatedByUserId.Should().Be(Creator.Id);
        allocation.ReversedByUserId.Should().Be(Voider.Id);
        allocation.ReversedByUserName.Should().Be(Voider.Name);
        window.AssertContains(allocation.ReversedAtUtc);
    }

    [Fact]
    public async Task VoidPayment_Replay_ByThirdUser_KeepsOriginalVoider()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var payment = await CreatePaymentAsync(Creator, "audit-pay-replay", 100m, Allocation(invoice.Id, 40m));
        (await SendAsync(Voider, HttpMethod.Post, $"/api/payments/{payment.Id}/anular", new VoidPaymentRequest())).StatusCode.Should().Be(HttpStatusCode.OK);
        var afterVoid = await LoadPaymentAsync(payment.Id);

        var replay = await SendAsync(Third, HttpMethod.Post, $"/api/payments/{payment.Id}/anular", new VoidPaymentRequest());

        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await LoadPaymentAsync(payment.Id);
        (stored.VoidedByUserId, stored.VoidedByUserName, stored.VoidedAtUtc)
            .Should().Be((Voider.Id, Voider.Name, afterVoid.VoidedAtUtc));
        var allocation = stored.Allocations.Single();
        (allocation.ReversedByUserId, allocation.ReversedByUserName, allocation.ReversedAtUtc)
            .Should().Be((Voider.Id, Voider.Name, afterVoid.Allocations.Single().ReversedAtUtc));
    }

    [Fact]
    public async Task AllocateLater_ByOtherUser_RecordsAllocator()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var payment = await CreatePaymentAsync(Creator, "audit-pay-later", 100m);
        var window = AuditWindow.Start();

        var response = await SendAsync(Third, HttpMethod.Post, $"/api/payments/{payment.Id}/allocations",
            new AllocatePaymentRequest { Allocations = [Allocation(invoice.Id, 30m)] });

        window.End();
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var stored = await LoadPaymentAsync(payment.Id);
        stored.CreatedByUserId.Should().Be(Creator.Id);
        var allocation = stored.Allocations.Should().ContainSingle().Subject;
        allocation.AllocatedByUserId.Should().Be(Third.Id);
        allocation.AllocatedByUserName.Should().Be(Third.Name);
        window.AssertContains(allocation.AllocatedAtUtc);
    }

    [Fact]
    public async Task ReverseAllocation_ByOtherUser_RecordsReverser_KeepsAllocator()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var payment = await CreatePaymentAsync(Creator, "audit-pay-reverse", 100m, Allocation(invoice.Id, 50m));
        var allocationId = (await LoadPaymentAsync(payment.Id)).Allocations.Single().Id;
        var window = AuditWindow.Start();

        var response = await SendAsync(Voider, HttpMethod.Post, $"/api/payments/{payment.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest { Reason = "Imputación equivocada" });

        window.End();
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var allocation = (await LoadPaymentAsync(payment.Id)).Allocations.Single();
        allocation.AllocatedByUserId.Should().Be(Creator.Id);
        allocation.AllocatedByUserName.Should().Be(Creator.Name);
        allocation.ReversedByUserId.Should().Be(Voider.Id);
        allocation.ReversedByUserName.Should().Be(Voider.Name);
        window.AssertContains(allocation.ReversedAtUtc);
    }

    [Fact]
    public async Task ReverseAllocation_Rejected_RecordsNothing()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var payment = await CreatePaymentAsync(Creator, "audit-pay-reverse-bad", 100m, Allocation(invoice.Id, 50m));
        var allocationId = (await LoadPaymentAsync(payment.Id)).Allocations.Single().Id;

        var missingReason = await SendAsync(Voider, HttpMethod.Post, $"/api/payments/{payment.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest { Reason = " " });
        var forbidden = await SendAsync(Reader, HttpMethod.Post, $"/api/payments/{payment.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest { Reason = "Consulta no puede" });

        missingReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var allocation = (await LoadPaymentAsync(payment.Id)).Allocations.Single();
        allocation.IsReversed.Should().BeFalse();
        allocation.ReversedByUserId.Should().BeNull();
        allocation.ReversedByUserName.Should().BeNull();
        allocation.ReversedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task PaymentCommands_RejectedForConsultaOrValidation_RecordNothing()
    {
        var invoice = await SeedInvoiceAsync(100m);
        var payment = await CreatePaymentAsync(Creator, "audit-pay-rejected", 100m);
        var paymentsBefore = await CountAsync(db => db.Payments);
        var allocationsBefore = await CountAsync(db => db.PaymentAllocations);

        var forbiddenCreate = await SendPaymentCreateAsync(Reader, "audit-pay-forbidden", 10m);
        var invalidCreate = await SendPaymentCreateAsync(Creator, "audit-pay-invalid", -5m);
        var forbiddenVoid = await SendAsync(Reader, HttpMethod.Post, $"/api/payments/{payment.Id}/anular", new VoidPaymentRequest());
        var forbiddenAllocate = await SendAsync(Reader, HttpMethod.Post, $"/api/payments/{payment.Id}/allocations",
            new AllocatePaymentRequest { Allocations = [Allocation(invoice.Id, 10m)] });
        var invalidAllocate = await SendAsync(Third, HttpMethod.Post, $"/api/payments/{payment.Id}/allocations",
            new AllocatePaymentRequest { Allocations = [Allocation(invoice.Id, 500m)] });

        forbiddenCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        invalidCreate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        forbiddenVoid.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        forbiddenAllocate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        invalidAllocate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CountAsync(db => db.Payments)).Should().Be(paymentsBefore);
        (await CountAsync(db => db.PaymentAllocations)).Should().Be(allocationsBefore);
        var stored = await LoadPaymentAsync(payment.Id);
        stored.IsVoided.Should().BeFalse();
        stored.VoidedByUserId.Should().BeNull();
        stored.VoidedByUserName.Should().BeNull();
        stored.VoidedAtUtc.Should().BeNull();
        stored.CreatedByUserId.Should().Be(Creator.Id);
    }

    // ---------- Invoices, credit notes, debit notes, quotes ----------

    [Fact]
    public async Task Invoice_CreateAndVoidByDifferentUsers_RecordsBothSeparately()
    {
        var created = await AssertCreatedAsync<InvoiceCompletaResponse>("/api/invoices", InvoiceRequest(), response => response.Id);
        await AssertVoidedAsync($"/api/invoices/{created.Id}/anular", new AnularInvoiceRequest { Motivo = "Error" },
            () => LoadAsync<Invoice>(created.Id), created.Window);
    }

    [Fact]
    public async Task CreditNote_CreateAndVoidByDifferentUsers_RecordsBothSeparately()
    {
        var created = await AssertCreatedAsync<CreditNoteCompletaResponse>("/api/notas-credito", CreditNoteRequest(), response => response.Id);
        await AssertVoidedAsync($"/api/notas-credito/{created.Id}/anular", new AnularCreditNoteRequest { Reason = "Error" },
            () => LoadAsync<CreditNote>(created.Id), created.Window);
    }

    [Fact]
    public async Task DebitNote_CreateAndVoidByDifferentUsers_RecordsBothSeparately()
    {
        var created = await AssertCreatedAsync<DebitNoteCompletaResponse>("/api/notas-debito", DebitNoteRequest(), response => response.Id);
        await AssertVoidedAsync($"/api/notas-debito/{created.Id}/anular", new AnularDebitNoteRequest { Reason = "Error" },
            () => LoadAsync<DebitNote>(created.Id), created.Window);
    }

    [Fact]
    public async Task Quote_CreateAndVoidByDifferentUsers_RecordsBothSeparately()
    {
        var created = await AssertCreatedAsync<QuoteCompletoResponse>("/api/quotes", QuoteRequest(), response => response.Id);
        await AssertVoidedAsync($"/api/quotes/{created.Id}/anular", new AnularQuoteRequest { Reason = "Error" },
            () => LoadAsync<Quote>(created.Id), created.Window);
    }

    [Fact]
    public async Task DocumentCreate_RejectedForConsultaOrValidation_CreatesNothing()
    {
        var before = await DocumentCountsAsync();

        var forbidden = new[]
        {
            await SendAsync(Reader, HttpMethod.Post, "/api/invoices", InvoiceRequest()),
            await SendAsync(Reader, HttpMethod.Post, "/api/notas-credito", CreditNoteRequest()),
            await SendAsync(Reader, HttpMethod.Post, "/api/notas-debito", DebitNoteRequest()),
            await SendAsync(Reader, HttpMethod.Post, "/api/quotes", QuoteRequest()),
            await SendDeliveryNoteCreateAsync(Reader, "audit-dn-forbidden", customerId: 1)
        };
        var invalid = new[]
        {
            await SendAsync(Creator, HttpMethod.Post, "/api/invoices", InvoiceRequest() with { CustomerId = 99999 }),
            await SendAsync(Creator, HttpMethod.Post, "/api/notas-credito", CreditNoteRequest() with { CustomerId = 99999 }),
            await SendAsync(Creator, HttpMethod.Post, "/api/notas-debito", DebitNoteRequest() with { CustomerId = 99999 }),
            await SendAsync(Creator, HttpMethod.Post, "/api/quotes", QuoteRequest() with { CustomerId = 99999 }),
            await SendDeliveryNoteCreateAsync(Creator, "audit-dn-invalid", customerId: 99999)
        };

        forbidden.Select(response => response.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.Forbidden);
        invalid.Select(response => response.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.BadRequest);
        (await DocumentCountsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task DocumentVoid_RejectedForConsultaOrActiveAllocation_RecordsNothing()
    {
        var invoice = await SeedInvoiceAsync(100m);
        await CreatePaymentAsync(Creator, "audit-void-guard", 50m, Allocation(invoice.Id, 50m));
        var quote = await AssertCreatedAsync<QuoteCompletoResponse>("/api/quotes", QuoteRequest(), response => response.Id);

        var blockedByAllocation = await SendAsync(Voider, HttpMethod.Post, $"/api/invoices/{invoice.Id}/anular", new AnularInvoiceRequest { Motivo = "x" });
        var forbidden = await SendAsync(Reader, HttpMethod.Post, $"/api/quotes/{quote.Id}/anular", new AnularQuoteRequest { Reason = "x" });

        blockedByAllocation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        foreach (var stored in new IAuditableVoid[] { await LoadAsync<Invoice>(invoice.Id), await LoadAsync<Quote>(quote.Id) })
        {
            stored.VoidedByUserId.Should().BeNull();
            stored.VoidedByUserName.Should().BeNull();
            stored.VoidedAtUtc.Should().BeNull();
        }
        (await LoadAsync<Invoice>(invoice.Id)).IsVoided.Should().BeFalse();
        (await LoadAsync<Quote>(quote.Id)).IsVoided.Should().BeFalse();
    }

    // ---------- Delivery notes ----------

    [Fact]
    public async Task DeliveryNote_Create_RecordsCreator()
    {
        var window = AuditWindow.Start();

        var response = await SendDeliveryNoteCreateAsync(Creator, "audit-dn-create", customerId: 1);

        window.End();
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var note = (await response.Content.ReadFromJsonAsync<DeliveryNoteResponse>())!;
        var stored = await LoadAsync<DeliveryNote>(note.Id);
        stored.CreatedByUserId.Should().Be(Creator.Id);
        stored.CreatedByUserName.Should().Be(Creator.Name);
        window.AssertContains(stored.CreatedAtUtc);
    }

    [Fact]
    public async Task DeliveryNote_IdempotentReplay_ByOtherUser_KeepsOriginalCreator()
    {
        var first = await SendDeliveryNoteCreateAsync(Creator, "audit-dn-replay", customerId: 1);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        var note = (await first.Content.ReadFromJsonAsync<DeliveryNoteResponse>())!;
        var original = await LoadAsync<DeliveryNote>(note.Id);

        var replay = await SendDeliveryNoteCreateAsync(Third, "audit-dn-replay", customerId: 1);

        replay.IsSuccessStatusCode.Should().BeTrue();
        var stored = await LoadAsync<DeliveryNote>(note.Id);
        (stored.CreatedByUserId, stored.CreatedByUserName, stored.CreatedAtUtc)
            .Should().Be((Creator.Id, Creator.Name, original.CreatedAtUtc));
    }

    // ---------- Helpers ----------

    private async Task<CreatedDocument> AssertCreatedAsync<TResponse>(string url, object request, Func<TResponse, int> id)
        where TResponse : class
    {
        var window = AuditWindow.Start();
        var response = await SendAsync(Creator, HttpMethod.Post, url, request);
        window.End();

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = (await response.Content.ReadFromJsonAsync<TResponse>())!;
        return new CreatedDocument(id(created), window);
    }

    private async Task AssertVoidedAsync<TEntity>(string url, object request, Func<Task<TEntity>> load, AuditWindow createWindow)
        where TEntity : IAuditableCreation, IAuditableVoid
    {
        var created = await load();
        created.CreatedByUserId.Should().Be(Creator.Id);
        created.CreatedByUserName.Should().Be(Creator.Name);
        createWindow.AssertContains(created.CreatedAtUtc);
        created.VoidedByUserId.Should().BeNull();
        created.VoidedByUserName.Should().BeNull();
        created.VoidedAtUtc.Should().BeNull();

        var window = AuditWindow.Start();
        var response = await SendAsync(Voider, HttpMethod.Post, url, request);
        window.End();

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var voided = await load();
        voided.CreatedByUserId.Should().Be(Creator.Id);
        voided.CreatedByUserName.Should().Be(Creator.Name);
        voided.CreatedAtUtc.Should().Be(created.CreatedAtUtc);
        voided.VoidedByUserId.Should().Be(Voider.Id);
        voided.VoidedByUserName.Should().Be(Voider.Name);
        window.AssertContains(voided.VoidedAtUtc);
    }

    private async Task<HttpResponseMessage> SendAsync(TestUser user, HttpMethod method, string url, object? body, string? idempotencyKey = null)
    {
        using var message = new HttpRequestMessage(method, url);
        if (body != null)
            message.Content = JsonContent.Create(body, body.GetType());
        message.Headers.Add(TestAuthenticationHandler.UserIdHeader, user.Id);
        message.Headers.Add(TestAuthenticationHandler.UserNameHeader, user.Name);
        message.Headers.Add(TestAuthenticationHandler.RoleHeader, user.Role);
        if (idempotencyKey != null)
            message.Headers.Add("Idempotency-Key", idempotencyKey);
        return await _client.SendAsync(message);
    }

    private Task<HttpResponseMessage> SendPaymentCreateAsync(TestUser user, string idempotencyKey, decimal amount, params CreatePaymentAllocationRequest[] allocations) =>
        SendAsync(user, HttpMethod.Post, "/api/payments", new CreatePaymentRequest
        {
            CustomerId = 1,
            BranchId = 1,
            PaymentDate = new DateTime(2026, 6, 15),
            AppliesTo = "Billing",
            Details = [new CreatePaymentDetailRequest { PaymentMethodId = 1, Amount = amount }],
            Allocations = allocations.ToList()
        }, idempotencyKey);

    private async Task<PaymentDetailResponse> CreatePaymentAsync(TestUser user, string idempotencyKey, decimal amount, params CreatePaymentAllocationRequest[] allocations)
    {
        var response = await SendPaymentCreateAsync(user, idempotencyKey, amount, allocations);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
    }

    private Task<HttpResponseMessage> SendDeliveryNoteCreateAsync(TestUser user, string idempotencyKey, int customerId) =>
        SendAsync(user, HttpMethod.Post, "/api/delivery-notes", new CreateDeliveryNoteRequest
        {
            BranchId = 1,
            CustomerId = customerId,
            AdjustStock = false,
            Details = [new CreateDeliveryNoteDetailRequest { ProductId = 1, Quantity = 1 }]
        }, idempotencyKey);

    private static CreatePaymentAllocationRequest Allocation(int invoiceId, decimal amount) =>
        new() { DocumentKind = "Invoice", DocumentId = invoiceId, Amount = amount };

    private static CreateInvoiceRequest InvoiceRequest() => new()
    {
        BranchId = 1,
        InvoiceType = "A",
        CustomerId = 1,
        Details = [new CreateInvoiceDetailRequest { ProductId = 1, Quantity = 1 }]
    };

    private static CreateCreditNoteRequest CreditNoteRequest() => new()
    {
        BranchId = 1,
        VoucherType = "A",
        CustomerId = 1,
        Details = [new CreateCreditNoteDetalleRequest { ProductId = 1, Quantity = 1 }]
    };

    private static CreateDebitNoteRequest DebitNoteRequest() => new()
    {
        BranchId = 1,
        VoucherType = "A",
        CustomerId = 1,
        Details = [new CreateDebitNoteDetalleRequest { ProductId = 1, Quantity = 1 }]
    };

    private static CreateQuoteRequest QuoteRequest() => new()
    {
        BranchId = 1,
        CustomerId = 1,
        Details = [new CreateQuoteDetalleRequest { ProductId = 1, Quantity = 1 }]
    };

    private async Task<Payment> LoadPaymentAsync(int id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        return await db.Payments.AsNoTracking().Include(payment => payment.Allocations).SingleAsync(payment => payment.Id == id);
    }

    private async Task<TEntity> LoadAsync<TEntity>(int id) where TEntity : class
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        return (await db.Set<TEntity>().FindAsync(id))!;
    }

    private async Task<int> CountAsync<TEntity>(Func<SPCDbContext, IQueryable<TEntity>> set)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        return await set(db).CountAsync();
    }

    private async Task<(int Invoices, int CreditNotes, int DebitNotes, int Quotes, int DeliveryNotes, int Movements)> DocumentCountsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        return (await db.Invoices.CountAsync(), await db.CreditNotes.CountAsync(), await db.DebitNotes.CountAsync(),
            await db.Quotes.CountAsync(), await db.DeliveryNotes.CountAsync(), await db.CurrentAccountMovements.CountAsync());
    }

    private async Task<Invoice> SeedInvoiceAsync(decimal total)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var invoice = new Invoice
        {
            BranchId = 1,
            InvoiceType = "A",
            PointOfSale = 2,
            InvoiceNumber = Interlocked.Increment(ref _nextDocumentNumber),
            InvoiceDate = new DateTime(2026, 5, 1),
            CustomerId = 1,
            Subtotal = total,
            Total = total
        };
        db.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }

    private sealed record TestUser(string Id, string Name, string Role);

    private sealed record CreatedDocument(int Id, AuditWindow Window);

    private sealed class AuditWindow
    {
        private readonly DateTime _start = DateTime.UtcNow;
        private DateTime _end = DateTime.MaxValue;

        public static AuditWindow Start() => new();

        public void End() => _end = DateTime.UtcNow;

        public void AssertContains(DateTime? timestamp)
        {
            timestamp.Should().NotBeNull();
            timestamp!.Value.Should().BeOnOrAfter(_start).And.BeOnOrBefore(_end);
        }
    }
}
