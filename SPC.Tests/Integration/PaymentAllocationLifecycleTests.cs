using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Later allocation (S4), manual reversal (S9) and payment void reversing allocations (S7).
/// </summary>
public class PaymentAllocationLifecycleTests : IClassFixture<SPCWebApplicationFactory>
{
    private static long _nextDocumentNumber = 980000;

    private readonly HttpClient _client;
    private readonly SPCWebApplicationFactory _factory;

    public PaymentAllocationLifecycleTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // S4
    [Fact]
    public async Task AllocateLater_AllocatesUnallocatedRemainder_WithoutNewMovement()
    {
        var first = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var second = await SeedInvoiceAsync(customerId: 1, total: 80m);
        var payment = await CreatePaymentAsync("life-later-ok", 150m, Allocation("Invoice", first.Id, 60m));
        var before = await SnapshotAsync();

        var response = await _client.PostAsJsonAsync($"/api/payments/{payment.Id}/allocations",
            AllocateRequest(Allocation("Invoice", second.Id, 80m), Allocation("Invoice", first.Id, 10m)));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var updated = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        updated.Id.Should().Be(payment.Id);
        updated.Allocations.Should().HaveCount(3);
        updated.AllocatedAmount.Should().Be(150m);
        updated.UnallocatedAmount.Should().Be(0m);
        updated.Allocations.Should().ContainSingle(a =>
            a.DocumentKind == "Invoice" && a.DocumentId == second.Id && a.Amount == 80m &&
            a.AllocatedAt == DateTime.Today && !a.IsReversed && a.ReversedAt == null && a.ReversalReason == null);

        var detail = await GetPaymentAsync(payment);
        detail.AllocatedAmount.Should().Be(150m);
        detail.UnallocatedAmount.Should().Be(0m);
        detail.Allocations.Should().HaveCount(3);

        var after = await SnapshotAsync();
        after.Allocations.Should().Be(before.Allocations + 2);
        after.Movements.Should().Be(before.Movements);
        after.Payments.Should().Be(before.Payments);

        var firstSettlement = await GetReceivableAsync("Invoice", first.Id);
        firstSettlement.Allocated.Should().Be(70m);
        firstSettlement.Outstanding.Should().Be(30m);
        firstSettlement.Status.Should().Be("Partial");
        var secondSettlement = await GetReceivableAsync("Invoice", second.Id);
        secondSettlement.Outstanding.Should().Be(0m);
        secondSettlement.Status.Should().Be("Paid");
    }

    // S4, S3
    [Fact]
    public async Task AllocateLater_RejectsAmountAboveRemainingUnallocated_AndChangesNothing()
    {
        var first = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var second = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-later-over", 100m, Allocation("Invoice", first.Id, 70m));

        await AssertAllocationRejectedAsync($"/api/payments/{payment.Id}/allocations",
            AllocateRequest(Allocation("Invoice", second.Id, 40m)),
            HttpStatusCode.BadRequest,
            "La suma imputada (40.00) supera el saldo a cuenta del pago (30.00)");

        var detail = await GetPaymentAsync(payment);
        detail.Allocations.Should().ContainSingle();
        detail.AllocatedAmount.Should().Be(70m);
        detail.UnallocatedAmount.Should().Be(30m);
        (await GetReceivableAsync("Invoice", second.Id)).Status.Should().Be("Pending");
    }

    // S4, S1
    [Fact]
    public async Task AllocateLater_RejectsVoidedPayment()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-later-voided", 50m);
        (await _client.PostAsJsonAsync($"/api/payments/{payment.Id}/anular", new VoidPaymentRequest())).StatusCode.Should().Be(HttpStatusCode.OK);

        await AssertAllocationRejectedAsync($"/api/payments/{payment.Id}/allocations",
            AllocateRequest(Allocation("Invoice", invoice.Id, 10m)),
            HttpStatusCode.BadRequest,
            "El pago está anulado");

        (await GetPaymentAsync(payment)).Allocations.Should().BeEmpty();
        (await GetReceivableAsync("Invoice", invoice.Id)).Status.Should().Be("Pending");
    }

    // S4
    [Fact]
    public async Task AllocateLater_ReturnsNotFoundForMissingPayment()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);

        await AssertAllocationRejectedAsync("/api/payments/987654/allocations",
            AllocateRequest(Allocation("Invoice", invoice.Id, 10m)),
            HttpStatusCode.NotFound,
            "Pago no encontrado");
    }

    // S4
    [Fact]
    public async Task AllocateLater_RejectsEmptyAllocations()
    {
        var payment = await CreatePaymentAsync("life-later-empty", 50m);

        await AssertAllocationRejectedAsync($"/api/payments/{payment.Id}/allocations",
            AllocateRequest(),
            HttpStatusCode.BadRequest,
            "Debe indicar al menos una imputación");

        var detail = await GetPaymentAsync(payment);
        detail.Allocations.Should().BeEmpty();
        detail.UnallocatedAmount.Should().Be(50m);
    }

    // S9
    [Fact]
    public async Task ReverseAllocation_MarksReversedWithReason_KeepsRow_AndRestoresBalances()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-reverse-ok", 100m, Allocation("Invoice", invoice.Id, 100m));
        var allocationId = payment.Allocations.Single().Id;
        (await GetReceivableAsync("Invoice", invoice.Id)).Status.Should().Be("Paid");
        var before = await SnapshotAsync();
        var startedAt = DateTime.Now.AddSeconds(-1);

        var response = await _client.PostAsJsonAsync($"/api/payments/{payment.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest { Reason = "  Imputado por error  " });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var updated = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        var reversed = updated.Allocations.Should().ContainSingle().Subject;
        reversed.Id.Should().Be(allocationId);
        reversed.IsReversed.Should().BeTrue();
        reversed.ReversalReason.Should().Be("Imputado por error");
        reversed.ReversedAt.Should().NotBeNull();
        reversed.ReversedAt!.Value.Should().BeOnOrAfter(startedAt).And.BeOnOrBefore(DateTime.Now.AddSeconds(1));
        reversed.Amount.Should().Be(100m);
        updated.AllocatedAmount.Should().Be(0m);
        updated.UnallocatedAmount.Should().Be(100m);

        var detail = await GetPaymentAsync(payment);
        detail.Allocations.Should().ContainSingle(a => a.Id == allocationId && a.IsReversed);
        detail.UnallocatedAmount.Should().Be(100m);

        var after = await SnapshotAsync();
        after.Should().Be(before with { ReversedAllocations = before.ReversedAllocations + 1 });

        var settlement = await GetReceivableAsync("Invoice", invoice.Id);
        settlement.Allocated.Should().Be(0m);
        settlement.Outstanding.Should().Be(100m);
        settlement.Status.Should().Be("Pending");
    }

    // S9
    [Fact]
    public async Task ReverseAllocation_RequiresReason()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-reverse-noreason", 100m, Allocation("Invoice", invoice.Id, 40m));
        var allocationId = payment.Allocations.Single().Id;

        await AssertReverseRejectedAsync($"/api/payments/{payment.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest { Reason = "   " },
            HttpStatusCode.BadRequest,
            "El motivo es requerido");
        await AssertReverseRejectedAsync($"/api/payments/{payment.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest(),
            HttpStatusCode.BadRequest,
            "El motivo es requerido");

        var detail = await GetPaymentAsync(payment);
        detail.Allocations.Should().ContainSingle(a => a.Id == allocationId && !a.IsReversed && a.ReversalReason == null);
        detail.AllocatedAmount.Should().Be(40m);
        (await GetReceivableAsync("Invoice", invoice.Id)).Allocated.Should().Be(40m);
    }

    // S9
    [Fact]
    public async Task ReverseAllocation_Twice_IsRejected()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-reverse-twice", 100m, Allocation("Invoice", invoice.Id, 40m));
        var allocationId = payment.Allocations.Single().Id;
        var url = $"/api/payments/{payment.Id}/allocations/{allocationId}/reverse";
        (await _client.PostAsJsonAsync(url, new ReversePaymentAllocationRequest { Reason = "Primero" })).StatusCode.Should().Be(HttpStatusCode.OK);

        await AssertReverseRejectedAsync(url,
            new ReversePaymentAllocationRequest { Reason = "Segundo" },
            HttpStatusCode.BadRequest,
            "La imputación ya está revertida");

        (await GetPaymentAsync(payment)).Allocations.Should().ContainSingle(a => a.IsReversed && a.ReversalReason == "Primero");
    }

    // S9
    [Fact]
    public async Task ReverseAllocation_OfAnotherPaymentOrMissing_ReturnsNotFound()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var owner = await CreatePaymentAsync("life-reverse-owner", 100m, Allocation("Invoice", invoice.Id, 40m));
        var other = await CreatePaymentAsync("life-reverse-other", 100m);
        var allocationId = owner.Allocations.Single().Id;

        await AssertReverseRejectedAsync($"/api/payments/{other.Id}/allocations/{allocationId}/reverse",
            new ReversePaymentAllocationRequest { Reason = "Error" },
            HttpStatusCode.NotFound,
            "Imputación no encontrada");
        await AssertReverseRejectedAsync($"/api/payments/{owner.Id}/allocations/987654/reverse",
            new ReversePaymentAllocationRequest { Reason = "Error" },
            HttpStatusCode.NotFound,
            "Imputación no encontrada");

        (await GetPaymentAsync(owner)).Allocations.Should().ContainSingle(a => !a.IsReversed);
    }

    // S7
    [Fact]
    public async Task VoidPayment_ReversesActiveAllocations_KeepsOneCompensatingMovement_AndReplayIsNoOp()
    {
        var first = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var second = await SeedDebitNoteAsync(customerId: 1, total: 50m);
        var third = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-void", 200m,
            Allocation("Invoice", first.Id, 100m),
            Allocation("DebitNote", second.Id, 20m),
            Allocation("Invoice", third.Id, 30m));
        var manuallyReversedId = payment.Allocations.Single(a => a.DocumentId == third.Id && a.DocumentKind == "Invoice").Id;
        (await _client.PostAsJsonAsync($"/api/payments/{payment.Id}/allocations/{manuallyReversedId}/reverse",
            new ReversePaymentAllocationRequest { Reason = "Manual" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var before = await SnapshotAsync();
        var startedAt = DateTime.Now.AddSeconds(-1);

        var response = await _client.PostAsJsonAsync($"/api/payments/{payment.Id}/anular", new VoidPaymentRequest { Reason = "Error" });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var voided = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        voided.IsVoided.Should().BeTrue();
        voided.Allocations.Should().HaveCount(3).And.OnlyContain(a => a.IsReversed);
        voided.Allocations.Where(a => a.Id != manuallyReversedId).Should().OnlyContain(a =>
            a.ReversalReason == "Anulación del pago" && a.ReversedAt >= startedAt);
        voided.Allocations.Single(a => a.Id == manuallyReversedId).ReversalReason.Should().Be("Manual");
        voided.AllocatedAmount.Should().Be(0m);
        voided.UnallocatedAmount.Should().Be(0m);

        var afterVoid = await SnapshotAsync();
        afterVoid.Allocations.Should().Be(before.Allocations);
        afterVoid.Movements.Should().Be(before.Movements + 1);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
            db.CurrentAccountMovements.Should().ContainSingle(m =>
                m.DocumentType == DocumentType.PaymentVoidBilling && m.DocumentNumber == payment.PaymentNumber &&
                m.BillingAmount == 200m && m.BudgetAmount == 0m);
        }

        (await GetReceivableAsync("Invoice", first.Id)).Status.Should().Be("Pending");
        (await GetReceivableAsync("DebitNote", second.Id)).Should().Match<ReceivableDocumentResponse>(d => d.Status == "Pending" && d.Outstanding == 50m);
        (await GetReceivableAsync("Invoice", third.Id)).Status.Should().Be("Pending");

        var replay = await _client.PostAsJsonAsync($"/api/pagos/{payment.Id}/anular", new VoidPaymentRequest { Reason = "Otra vez" });
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replayed = (await replay.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        replayed.Allocations.Select(a => (a.Id, a.ReversalReason, a.ReversedAt))
            .Should().BeEquivalentTo(voided.Allocations.Select(a => (a.Id, a.ReversalReason, a.ReversedAt)));
        (await SnapshotAsync()).Should().Be(afterVoid);
    }

    // S4, S9 legacy routes
    [Fact]
    public async Task LegacyPagosGroup_ExposesAllocateAndReverseRoutes()
    {
        var invoice = await SeedInvoiceAsync(customerId: 1, total: 100m);
        var payment = await CreatePaymentAsync("life-legacy", 100m);

        var allocate = await _client.PostAsJsonAsync($"/api/pagos/{payment.Id}/allocations",
            AllocateRequest(Allocation("Invoice", invoice.Id, 25m)));
        allocate.StatusCode.Should().Be(HttpStatusCode.OK, await allocate.Content.ReadAsStringAsync());
        var allocated = (await allocate.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        allocated.UnallocatedAmount.Should().Be(75m);

        var reverse = await _client.PostAsJsonAsync($"/api/pagos/{payment.Id}/allocations/{allocated.Allocations.Single().Id}/reverse",
            new ReversePaymentAllocationRequest { Reason = "Legacy" });
        reverse.StatusCode.Should().Be(HttpStatusCode.OK, await reverse.Content.ReadAsStringAsync());
        var reversed = (await reverse.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        reversed.UnallocatedAmount.Should().Be(100m);
        reversed.Allocations.Should().ContainSingle(a => a.IsReversed && a.ReversalReason == "Legacy");
    }

    private static AllocatePaymentRequest AllocateRequest(params CreatePaymentAllocationRequest[] allocations) =>
        new() { Allocations = allocations.ToList() };

    private static CreatePaymentAllocationRequest Allocation(string kind, int documentId, decimal amount) =>
        new() { DocumentKind = kind, DocumentId = documentId, Amount = amount };

    private async Task<PaymentDetailResponse> CreatePaymentAsync(string idempotencyKey, decimal amount, params CreatePaymentAllocationRequest[] allocations)
    {
        var request = new CreatePaymentRequest
        {
            CustomerId = 1,
            BranchId = 1,
            PaymentDate = new DateTime(2026, 6, 15),
            AppliesTo = "Billing",
            Details = [new CreatePaymentDetailRequest { PaymentMethodId = 1, Amount = amount }],
            Allocations = allocations.ToList()
        };
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/payments") { Content = JsonContent.Create(request) };
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        var response = await _client.SendAsync(message);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
    }

    private async Task<PaymentDetailResponse> GetPaymentAsync(PaymentDetailResponse payment) =>
        (await _client.GetFromJsonAsync<PaymentDetailResponse>($"/api/payments/{payment.PaymentNumber}?branchId={payment.BranchId}"))!;

    private Task AssertAllocationRejectedAsync(string url, AllocatePaymentRequest request, HttpStatusCode status, string expectedMessage) =>
        AssertRejectedAsync(() => _client.PostAsJsonAsync(url, request), status, expectedMessage);

    private Task AssertReverseRejectedAsync(string url, ReversePaymentAllocationRequest request, HttpStatusCode status, string expectedMessage) =>
        AssertRejectedAsync(() => _client.PostAsJsonAsync(url, request), status, expectedMessage);

    private async Task AssertRejectedAsync(Func<Task<HttpResponseMessage>> send, HttpStatusCode status, string expectedMessage)
    {
        var before = await SnapshotAsync();

        var response = await send();

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("error").GetString().Should().Be(expectedMessage);
        (await SnapshotAsync()).Should().Be(before);
    }

    private async Task<StateSnapshot> SnapshotAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var reversed = await db.PaymentAllocations.CountAsync(allocation => allocation.IsReversed);
        return new StateSnapshot(
            await db.Payments.CountAsync(),
            await db.PaymentAllocations.CountAsync(),
            reversed,
            await db.CurrentAccountMovements.CountAsync());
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

    private Task<Invoice> SeedInvoiceAsync(int customerId, decimal total) =>
        SeedAsync(new Invoice
        {
            BranchId = 1,
            InvoiceType = "A",
            PointOfSale = 2,
            InvoiceNumber = NextNumber(),
            InvoiceDate = new DateTime(2026, 5, 1),
            CustomerId = customerId,
            Subtotal = total,
            Total = total
        });

    private Task<DebitNote> SeedDebitNoteAsync(int customerId, decimal total) =>
        SeedAsync(new DebitNote
        {
            BranchId = 1,
            VoucherType = VoucherType.DebitNoteA,
            PointOfSale = 2,
            DebitNoteNumber = NextNumber(),
            DebitNoteDate = new DateTime(2026, 5, 1),
            CustomerId = customerId,
            Subtotal = total,
            Total = total
        });

    private sealed record StateSnapshot(int Payments, int Allocations, int ReversedAllocations, int Movements);
}
