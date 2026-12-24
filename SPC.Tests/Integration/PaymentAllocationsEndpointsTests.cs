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
using SPC.Shared.Errors;
using SPC.Shared.Models;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

public class PaymentAllocationsEndpointsTests : IClassFixture<SPCWebApplicationFactory>
{
    private static long _nextDocumentNumber = 990000;

    private readonly HttpClient _client;
    private readonly SPCWebApplicationFactory _factory;

    public PaymentAllocationsEndpointsTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreatePayment_WithAllocationsToInvoiceAndDebitNote_PersistsAllocationsAndPostsOnlyTheAggregateMovement()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        var debitNote = await SeedDebitNoteAsync(_factory.Services, customerId: 1, total: 50m);
        var before = await SnapshotAsync(_factory.Services);
        var request = BillingPayment(1, 200m,
            Allocation("Invoice", invoice.Id, 100m),
            Allocation("DebitNote", debitNote.Id, 30m));

        var response = await PostPaymentAsync(_client, "alloc-create-l1", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        created.TotalAmount.Should().Be(200m);
        created.AllocatedAmount.Should().Be(130m);
        created.UnallocatedAmount.Should().Be(70m);
        created.Allocations.Should().HaveCount(2);
        created.Allocations.Should().ContainSingle(a =>
            a.DocumentKind == "Invoice" && a.DocumentId == invoice.Id && a.Amount == 100m &&
            a.DocumentDescription == $"Factura A 0002-{invoice.InvoiceNumber:D8}" &&
            a.AllocatedAt == request.PaymentDate.Date && !a.IsReversed && a.ReversedAt == null && a.ReversalReason == null);
        created.Allocations.Should().ContainSingle(a =>
            a.DocumentKind == "DebitNote" && a.DocumentId == debitNote.Id && a.Amount == 30m &&
            a.DocumentDescription == $"Nota de Débito A 0002-{debitNote.DebitNoteNumber:D8}");

        var detail = await _client.GetFromJsonAsync<PaymentDetailResponse>($"/api/payments/{created.PaymentNumber}?branchId=1");
        detail!.Allocations.Should().HaveCount(2);
        detail.AllocatedAmount.Should().Be(130m);
        detail.UnallocatedAmount.Should().Be(70m);

        var after = await SnapshotAsync(_factory.Services);
        after.Payments.Should().Be(before.Payments + 1);
        after.Allocations.Should().Be(before.Allocations + 2);
        after.Movements.Should().Be(before.Movements + 1);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
            db.CurrentAccountMovements.Should().ContainSingle(m =>
                m.DocumentType == DocumentType.Payment && m.DocumentNumber == created.PaymentNumber &&
                m.CustomerId == 1 && m.BillingAmount == -200m && m.BudgetAmount == 0m);
        }

        var invoiceSettlement = await GetReceivableAsync(_client, "Invoice", invoice.Id);
        invoiceSettlement.Status.Should().Be("Paid");
        invoiceSettlement.Outstanding.Should().Be(0m);
        invoiceSettlement.Allocated.Should().Be(100m);
        invoiceSettlement.Total.Should().Be(100m);
        invoiceSettlement.CustomerId.Should().Be(1);
        invoiceSettlement.Description.Should().Be($"Factura A 0002-{invoice.InvoiceNumber:D8}");

        var debitNoteSettlement = await GetReceivableAsync(_client, "DebitNote", debitNote.Id);
        debitNoteSettlement.Status.Should().Be("Partial");
        debitNoteSettlement.Outstanding.Should().Be(20m);
        debitNoteSettlement.Allocated.Should().Be(30m);
    }

    [Fact]
    public async Task CreatePayment_WithoutAllocations_ReportsWholeTotalAsUnallocated()
    {
        var response = await PostPaymentAsync(_client, "alloc-none", BillingPayment(1, 40m));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        created.Allocations.Should().BeEmpty();
        created.AllocatedAmount.Should().Be(0m);
        created.UnallocatedAmount.Should().Be(40m);
    }

    [Fact]
    public async Task CreatePayment_UsesOutstandingReducedByActiveLinkedCreditNotesOnly()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        await SeedCreditNoteAsync(invoice, 30m, isVoided: false);
        await SeedCreditNoteAsync(invoice, 20m, isVoided: true);

        await AssertRejectedAsync(_client, _factory.Services, "alloc-nc-over",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 80m)),
            "El importe imputado (80.00) supera el saldo pendiente del comprobante (70.00)");

        var response = await PostPaymentAsync(_client, "alloc-nc-ok", BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 70m)));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());

        var settlement = await GetReceivableAsync(_client, "Invoice", invoice.Id);
        settlement.Total.Should().Be(100m);
        settlement.LinkedCreditNotes.Should().Be(30m);
        settlement.Allocated.Should().Be(70m);
        settlement.Outstanding.Should().Be(0m);
        settlement.Status.Should().Be("Paid");
    }

    [Fact]
    public async Task CreatePayment_RejectsAllocationsExceedingPaymentTotal()
    {
        var first = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        var second = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);

        await AssertRejectedAsync(_client, _factory.Services, "alloc-sum-over",
            BillingPayment(1, 100m, Allocation("Invoice", first.Id, 60m), Allocation("Invoice", second.Id, 50m)),
            "La suma imputada (110.00) supera el saldo a cuenta del pago (100.00)");
    }

    [Fact]
    public async Task CreatePayment_RejectsNonPositiveOrOverPreciseAmounts()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        const string message = "Cada importe imputado debe ser positivo y tener como máximo 2 decimales";

        await AssertRejectedAsync(_client, _factory.Services, "alloc-zero",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 0m)), message);
        await AssertRejectedAsync(_client, _factory.Services, "alloc-decimals",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 10.005m)), message);
    }

    [Fact]
    public async Task CreatePayment_RejectsBillingPaymentAllocatedToBudgetDocuments()
    {
        var quote = await SeedQuoteAsync(_factory.Services, customerId: 1, total: 50m);
        var internalDebitNote = await SeedInternalDebitNoteAsync(_factory.Services, customerId: 1, total: 50m);
        const string message = "Un pago de Línea 1 solo puede imputarse a Facturas y ND";

        await AssertRejectedAsync(_client, _factory.Services, "alloc-l1-quote",
            BillingPayment(1, 50m, Allocation("Quote", quote.Id, 10m)), message);
        await AssertRejectedAsync(_client, _factory.Services, "alloc-l1-ndi",
            BillingPayment(1, 50m, Allocation("InternalDebitNote", internalDebitNote.Id, 10m)), message);
    }

    [Fact]
    public async Task CreatePayment_BudgetPayment_AllocatesToQuotesAndInternalDebitNotes_AndRejectsBillingDocuments()
    {
        using var enabledFactory = DualLineFactory();
        using var client = enabledFactory.CreateClient();
        var invoice = await SeedInvoiceAsync(enabledFactory.Services, customerId: 2, total: 50m);
        var debitNote = await SeedDebitNoteAsync(enabledFactory.Services, customerId: 2, total: 50m);
        var quote = await SeedQuoteAsync(enabledFactory.Services, customerId: 2, total: 60m);
        var internalDebitNote = await SeedInternalDebitNoteAsync(enabledFactory.Services, customerId: 2, total: 40m);
        const string message = "Un pago de Línea 2 solo puede imputarse a Presupuestos y NDI";

        await AssertRejectedAsync(client, enabledFactory.Services, "alloc-l2-invoice",
            BudgetPayment(2, 50m, Allocation("Invoice", invoice.Id, 10m)), message);
        await AssertRejectedAsync(client, enabledFactory.Services, "alloc-l2-debit",
            BudgetPayment(2, 50m, Allocation("DebitNote", debitNote.Id, 10m)), message);

        var before = await SnapshotAsync(enabledFactory.Services);
        var response = await PostPaymentAsync(client, "alloc-l2-ok",
            BudgetPayment(2, 100m, Allocation("Quote", quote.Id, 60m), Allocation("InternalDebitNote", internalDebitNote.Id, 15m)));

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        created.AllocatedAmount.Should().Be(75m);
        created.UnallocatedAmount.Should().Be(25m);
        created.Allocations.Should().ContainSingle(a => a.DocumentKind == "Quote" && a.DocumentDescription == $"Presupuesto {quote.QuoteNumber}");
        created.Allocations.Should().ContainSingle(a => a.DocumentKind == "InternalDebitNote" && a.DocumentDescription == $"NDI A {internalDebitNote.InternalDebitNumber}");
        var after = await SnapshotAsync(enabledFactory.Services);
        after.Movements.Should().Be(before.Movements + 1);
        using (var scope = enabledFactory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<SPCDbContext>().CurrentAccountMovements.Should().ContainSingle(m =>
                m.DocumentType == DocumentType.Payment && m.DocumentNumber == created.PaymentNumber &&
                m.BillingAmount == 0m && m.BudgetAmount == -100m);
        }

        (await GetReceivableAsync(client, "Quote", quote.Id)).Status.Should().Be("Paid");
        var ndiSettlement = await GetReceivableAsync(client, "InternalDebitNote", internalDebitNote.Id);
        ndiSettlement.Status.Should().Be("Partial");
        ndiSettlement.Outstanding.Should().Be(25m);
    }

    [Fact]
    public async Task CreatePayment_RejectedAllocations_CarryTheirCodesAndParameters()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);

        var single = await PostPaymentAsync(_client, "alloc-code-over",
            BillingPayment(1, 200m, Allocation("Invoice", invoice.Id, 150m)));
        var many = await PostPaymentAsync(_client, "alloc-code-many",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 150m), Allocation("Invoice", 987654, 1m)));
        var missing = await PostPaymentAsync(_client, "alloc-code-missing",
            BillingPayment(1, 100m, Allocation("Invoice", 987654, 10m)));
        var badKind = await PostPaymentAsync(_client, "alloc-code-kind",
            BillingPayment(1, 100m, Allocation("Receipt", invoice.Id, 10m)));

        var overBalance = await ReadErrorAsync(single);
        overBalance.GetProperty("error").GetString().Should().Be("El importe imputado (150.00) supera el saldo pendiente del comprobante (100.00)");
        overBalance.GetProperty("code").GetString().Should().Be(BusinessErrorCodes.AllocationExceedsBalance);
        overBalance.GetProperty("parameters").EnumerateArray().Select(item => item.GetString()).Should().Equal("150.00", "100.00");
        overBalance.GetProperty("errors").EnumerateArray().Should().HaveCount(1);
        overBalance.GetProperty("codes").EnumerateArray().Select(item => item.GetString()).Should().Equal(BusinessErrorCodes.AllocationExceedsBalance);
        overBalance.GetProperty("errorParameters")[0].EnumerateArray().Select(item => item.GetString()).Should().Equal("150.00", "100.00");

        // Same payment total, document not found at the second line: first failure wins, one error.
        var notFound = await ReadErrorAsync(many);
        notFound.GetProperty("code").GetString().Should().Be(BusinessErrorCodes.AllocationDocumentNotFound);

        (await ReadErrorAsync(missing)).GetProperty("code").GetString().Should().Be(BusinessErrorCodes.AllocationDocumentNotFound);

        var kind = await ReadErrorAsync(badKind);
        kind.GetProperty("error").GetString().Should().Be("Tipo de comprobante no válido: Receipt");
        kind.GetProperty("code").GetString().Should().Be(BusinessErrorCodes.AllocationKindInvalid);
        kind.GetProperty("parameters").EnumerateArray().Select(item => item.GetString()).Should().Equal("Receipt");
    }

    [Fact]
    public async Task CreatePayment_SeveralAllocationErrors_HaveTheUmbrellaCodeAndOneCodePerError()
    {
        var first = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        var second = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);

        var response = await PostPaymentAsync(_client, "alloc-code-umbrella",
            BillingPayment(1, 100m, Allocation("Invoice", first.Id, 120m), Allocation("Invoice", second.Id, 100m)));

        var json = await ReadErrorAsync(response);
        json.GetProperty("code").GetString().Should().Be(BusinessErrorCodes.AllocationInvalid);
        json.TryGetProperty("parameters", out _).Should().BeFalse();
        json.GetProperty("codes").EnumerateArray().Select(item => item.GetString())
            .Should().Equal(BusinessErrorCodes.AllocationExceedsBalance, BusinessErrorCodes.AllocationExceedsPayment);
        json.GetProperty("errorParameters")[1].EnumerateArray().Select(item => item.GetString()).Should().Equal("220.00", "100.00");
        json.GetProperty("error").GetString().Should().Be(string.Join("; ", json.GetProperty("errors").EnumerateArray().Select(item => item.GetString())));
    }

    private static async Task<JsonElement> ReadErrorAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    [Fact]
    public async Task CreatePayment_RejectsDocumentOfAnotherCustomer()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 2, total: 100m);

        await AssertRejectedAsync(_client, _factory.Services, "alloc-other-customer",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 10m)),
            "El comprobante no pertenece al cliente del pago");
    }

    [Fact]
    public async Task CreatePayment_RejectsVoidedDocument()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m, isVoided: true);

        await AssertRejectedAsync(_client, _factory.Services, "alloc-voided",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 10m)),
            "El comprobante está anulado");
    }

    [Fact]
    public async Task CreatePayment_RejectsMissingDocumentAndUnknownKind()
    {
        await AssertRejectedAsync(_client, _factory.Services, "alloc-missing",
            BillingPayment(1, 100m, Allocation("Invoice", 987654, 10m)),
            "Comprobante no encontrado");

        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        var response = await PostPaymentAsync(_client, "alloc-bad-kind", BillingPayment(1, 100m, Allocation("Receipt", invoice.Id, 10m)));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreatePayment_RejectsRepeatedDocument()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);

        await AssertRejectedAsync(_client, _factory.Services, "alloc-repeated",
            BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 10m), Allocation("Invoice", invoice.Id, 20m)),
            "El comprobante está repetido en la imputación");
    }

    [Fact]
    public async Task CreatePayment_AllowsAllocatingDocumentIssuedByAnotherBranch()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m, branchId: 1);
        var request = BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 40m));
        request.BranchId = 2;

        var response = await PostPaymentAsync(_client, "alloc-other-branch", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = (await response.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        created.BranchId.Should().Be(2);
        created.Allocations.Should().ContainSingle(a => a.DocumentId == invoice.Id && a.Amount == 40m);
        (await GetReceivableAsync(_client, "Invoice", invoice.Id)).Status.Should().Be("Partial");
    }

    [Fact]
    public async Task CreatePayment_ReplaysAllocationsIdempotently_AndConflictsOnDifferentAllocations()
    {
        var invoice = await SeedInvoiceAsync(_factory.Services, customerId: 1, total: 100m);
        var request = BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 25m));

        var first = await PostPaymentAsync(_client, "alloc-replay", request);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await first.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        var afterFirst = await SnapshotAsync(_factory.Services);

        var replay = await PostPaymentAsync(_client, "alloc-replay", request);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replayed = (await replay.Content.ReadFromJsonAsync<PaymentDetailResponse>())!;
        replayed.Id.Should().Be(created.Id);
        replayed.Allocations.Should().ContainSingle();
        (await SnapshotAsync(_factory.Services)).Should().Be(afterFirst);

        var conflicting = await PostPaymentAsync(_client, "alloc-replay", BillingPayment(1, 100m, Allocation("Invoice", invoice.Id, 26m)));
        conflicting.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SnapshotAsync(_factory.Services)).Should().Be(afterFirst);
        (await GetReceivableAsync(_client, "Invoice", invoice.Id)).Allocated.Should().Be(25m);
    }

    [Fact]
    public async Task AllocatableDocuments_ListsOpenDocumentsOfCustomerAndLine_AndHistoricalOnlyOnRequest()
    {
        const int customerId = 4;
        var pending = await SeedInvoiceAsync(_factory.Services, customerId, 100m, date: new DateTime(2026, 1, 3));
        var partial = await SeedInvoiceAsync(_factory.Services, customerId, 100m, date: new DateTime(2026, 1, 1));
        var paid = await SeedInvoiceAsync(_factory.Services, customerId, 30m, date: new DateTime(2026, 1, 2));
        var debitNote = await SeedDebitNoteAsync(_factory.Services, customerId, 20m, date: new DateTime(2026, 1, 2));
        var voided = await SeedInvoiceAsync(_factory.Services, customerId, 100m, isVoided: true);
        var historical = await SeedInvoiceAsync(_factory.Services, customerId, 100m, isHistorical: true);
        var historicalAllocated = await SeedInvoiceAsync(_factory.Services, customerId, 100m, isHistorical: true);
        var otherCustomer = await SeedInvoiceAsync(_factory.Services, customerId: 3, total: 100m);
        var quote = await SeedQuoteAsync(_factory.Services, customerId, 100m);

        var allocation = await PostPaymentAsync(_client, "alloc-list-setup", BillingPayment(customerId, 100m,
            Allocation("Invoice", partial.Id, 40m),
            Allocation("Invoice", paid.Id, 30m),
            Allocation("Invoice", historicalAllocated.Id, 10m)));
        allocation.StatusCode.Should().Be(HttpStatusCode.Created, await allocation.Content.ReadAsStringAsync());

        var documents = await GetAllocatableAsync(_client, $"/api/payments/allocatable-documents?customerId={customerId}&appliesTo=Billing");
        var ids = documents.Select(document => document.DocumentId).ToList();
        documents.Should().Contain(d => d.DocumentKind == "Invoice" && d.DocumentId == pending.Id && d.Status == "Pending" && d.Outstanding == 100m);
        documents.Should().Contain(d => d.DocumentKind == "Invoice" && d.DocumentId == partial.Id && d.Status == "Partial" && d.Outstanding == 60m && d.Allocated == 40m);
        documents.Should().Contain(d => d.DocumentKind == "Invoice" && d.DocumentId == historicalAllocated.Id && d.Status == "Partial" && d.Outstanding == 90m);
        documents.Should().Contain(d => d.DocumentKind == "DebitNote" && d.DocumentId == debitNote.Id && d.Status == "Pending");
        documents.Should().NotContain(d => d.DocumentKind == "Invoice" && (d.DocumentId == paid.Id || d.DocumentId == voided.Id || d.DocumentId == historical.Id || d.DocumentId == otherCustomer.Id));
        documents.Should().NotContain(d => d.DocumentKind == "Quote");
        documents.Should().OnlyContain(d => d.CustomerId == customerId);
        documents.Select(d => d.Date).Should().BeInAscendingOrder();
        ids.IndexOf(partial.Id).Should().BeLessThan(ids.IndexOf(pending.Id));

        var withHistorical = await GetAllocatableAsync(_client, $"/api/pagos/allocatable-documents?customerId={customerId}&appliesTo=Billing&includeHistorical=true");
        withHistorical.Should().Contain(d => d.DocumentKind == "Invoice" && d.DocumentId == historical.Id && d.Status == "Unknown" && d.Outstanding == 100m);
        withHistorical.Should().NotContain(d => d.DocumentKind == "Invoice" && (d.DocumentId == paid.Id || d.DocumentId == voided.Id));

        var budgetDocuments = await GetAllocatableAsync(_client, $"/api/payments/allocatable-documents?customerId={customerId}&appliesTo=Budget");
        budgetDocuments.Should().ContainSingle(d => d.DocumentKind == "Quote" && d.DocumentId == quote.Id && d.Status == "Pending" && d.Description == $"Presupuesto {quote.QuoteNumber}");
        budgetDocuments.Should().NotContain(d => d.DocumentKind == "Invoice" || d.DocumentKind == "DebitNote");

        (await GetReceivableAsync(_client, "Invoice", historical.Id)).Status.Should().Be("Unknown");
        (await GetReceivableAsync(_client, "Invoice", historicalAllocated.Id)).Status.Should().Be("Partial");
    }

    [Fact]
    public async Task AllocatableDocuments_RejectsMissingCustomerOrInvalidLine()
    {
        (await _client.GetAsync("/api/payments/allocatable-documents?appliesTo=Billing")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _client.GetAsync("/api/payments/allocatable-documents?customerId=1&appliesTo=Other")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _client.GetAsync("/api/payments/allocatable-documents?customerId=1")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetReceivable_ReturnsNotFoundForMissingDocument_AndBadRequestForUnknownKind()
    {
        (await _client.GetAsync("/api/receivables/Invoice/987655")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _client.GetAsync("/api/receivables/Receipt/1")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private WebApplicationFactory<Program> DualLineFactory() => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Licensing:Features:DualLineCurrentAccount"] = "true"
            })));

    private static CreatePaymentRequest BillingPayment(int customerId, decimal amount, params CreatePaymentAllocationRequest[] allocations) =>
        Payment(customerId, "Billing", amount, allocations);

    private static CreatePaymentRequest BudgetPayment(int customerId, decimal amount, params CreatePaymentAllocationRequest[] allocations) =>
        Payment(customerId, "Budget", amount, allocations);

    private static CreatePaymentRequest Payment(int customerId, string appliesTo, decimal amount, CreatePaymentAllocationRequest[] allocations) => new()
    {
        CustomerId = customerId,
        BranchId = 1,
        PaymentDate = new DateTime(2026, 6, 15),
        AppliesTo = appliesTo,
        Details = [new CreatePaymentDetailRequest { PaymentMethodId = 1, Amount = amount }],
        Allocations = allocations.ToList()
    };

    private static CreatePaymentAllocationRequest Allocation(string kind, int documentId, decimal amount) =>
        new() { DocumentKind = kind, DocumentId = documentId, Amount = amount };

    private static async Task<HttpResponseMessage> PostPaymentAsync(HttpClient client, string idempotencyKey, CreatePaymentRequest request)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/payments") { Content = JsonContent.Create(request) };
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(message);
    }

    private static async Task AssertRejectedAsync(HttpClient client, IServiceProvider services, string idempotencyKey, CreatePaymentRequest request, string expectedMessage)
    {
        var before = await SnapshotAsync(services);

        var response = await PostPaymentAsync(client, idempotencyKey, request);

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("error").GetString().Should().Be(expectedMessage);
        (await SnapshotAsync(services)).Should().Be(before);
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SPCDbContext>().Payments.Should().NotContain(payment => payment.IdempotencyKey == idempotencyKey);
    }

    private static async Task<StateSnapshot> SnapshotAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var sequences = await db.BranchPaymentSequences.AsNoTracking()
            .OrderBy(sequence => sequence.BranchId)
            .Select(sequence => $"{sequence.BranchId}:{sequence.NextPaymentNumber}")
            .ToListAsync();
        return new StateSnapshot(
            await db.Payments.CountAsync(),
            await db.PaymentAllocations.CountAsync(),
            await db.CurrentAccountMovements.CountAsync(),
            string.Join(",", sequences));
    }

    private static async Task<ReceivableDocumentResponse> GetReceivableAsync(HttpClient client, string kind, int id)
    {
        var response = await client.GetAsync($"/api/receivables/{kind}/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReceivableDocumentResponse>())!;
    }

    private static async Task<List<ReceivableDocumentResponse>> GetAllocatableAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<List<ReceivableDocumentResponse>>())!;
    }

    private static long NextNumber() => Interlocked.Increment(ref _nextDocumentNumber);

    private static async Task<T> SeedAsync<T>(IServiceProvider services, T entity) where T : class
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    private static Task<Invoice> SeedInvoiceAsync(IServiceProvider services, int customerId, decimal total, int branchId = 1,
        bool isVoided = false, bool isHistorical = false, DateTime? date = null) =>
        SeedAsync(services, new Invoice
        {
            BranchId = branchId,
            InvoiceType = "A",
            PointOfSale = 2,
            InvoiceNumber = NextNumber(),
            InvoiceDate = date ?? new DateTime(2026, 5, 1),
            CustomerId = customerId,
            Subtotal = total,
            Total = total,
            IsVoided = isVoided,
            IsHistoricalSettlement = isHistorical
        });

    private static Task<DebitNote> SeedDebitNoteAsync(IServiceProvider services, int customerId, decimal total, DateTime? date = null) =>
        SeedAsync(services, new DebitNote
        {
            BranchId = 1,
            VoucherType = VoucherType.DebitNoteA,
            PointOfSale = 2,
            DebitNoteNumber = NextNumber(),
            DebitNoteDate = date ?? new DateTime(2026, 5, 1),
            CustomerId = customerId,
            Subtotal = total,
            Total = total
        });

    private static Task<Quote> SeedQuoteAsync(IServiceProvider services, int customerId, decimal total) =>
        SeedAsync(services, new Quote
        {
            BranchId = 1,
            QuoteNumber = NextNumber(),
            QuoteDate = new DateTime(2026, 5, 1),
            CustomerId = customerId,
            Subtotal = total,
            Total = total
        });

    private static Task<InternalDebitNote> SeedInternalDebitNoteAsync(IServiceProvider services, int customerId, decimal total) =>
        SeedAsync(services, new InternalDebitNote
        {
            BranchId = 1,
            VoucherType = VoucherType.DebitNoteA,
            InternalDebitNumber = NextNumber(),
            DebitDate = new DateTime(2026, 5, 1),
            CustomerId = customerId,
            Subtotal = total,
            Total = total
        });

    private Task<CreditNote> SeedCreditNoteAsync(Invoice invoice, decimal total, bool isVoided) =>
        SeedAsync(_factory.Services, new CreditNote
        {
            BranchId = invoice.BranchId,
            VoucherType = VoucherType.CreditNoteA,
            PointOfSale = 2,
            CreditNoteNumber = NextNumber(),
            CreditNoteDate = new DateTime(2026, 5, 2),
            CustomerId = invoice.CustomerId,
            InvoiceId = invoice.Id,
            Subtotal = total,
            Total = total,
            IsVoided = isVoided
        });

    private sealed record StateSnapshot(int Payments, int Allocations, int Movements, string Sequences);
}
