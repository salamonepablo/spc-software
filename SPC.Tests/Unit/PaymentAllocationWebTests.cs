extern alias SPCWEB;

using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using AllocationPickerState = SPCWEB::SPC.Web.Components.Payments.AllocationPickerState;
using ApiService = SPCWEB::SPC.Web.Services.ApiService;
using CreatePaymentAllocationDto = SPCWEB::SPC.Web.Services.Models.CreatePaymentAllocationDto;
using CreatePaymentDetailDto = SPCWEB::SPC.Web.Services.Models.CreatePaymentDetailDto;
using CreatePaymentDto = SPCWEB::SPC.Web.Services.Models.CreatePaymentDto;
using ReceivableDocumentDto = SPCWEB::SPC.Web.Services.Models.ReceivableDocumentDto;
using SettlementStatusLabel = SPCWEB::SPC.Web.Components.Payments.SettlementStatusLabel;

namespace SPC.Tests.Unit;

/// <summary>
/// Web client and allocation picker logic for payment allocations (S10, L11).
/// </summary>
public class PaymentAllocationWebTests
{
    private const string PaymentDetailJson =
        "{\"id\":7,\"paymentNumber\":55,\"totalAmount\":100,\"allocatedAmount\":60,\"unallocatedAmount\":40," +
        "\"allocations\":[{\"id\":3,\"documentKind\":\"Invoice\",\"documentId\":9,\"documentDescription\":\"Factura A 0002-00000009\"," +
        "\"amount\":60,\"allocatedAt\":\"2026-11-03T00:00:00\",\"isReversed\":false}]}";

    [Theory]
    [InlineData("Billing", false, "/api/payments/allocatable-documents?customerId=14&appliesTo=Billing&includeHistorical=false")]
    [InlineData("Budget", true, "/api/payments/allocatable-documents?customerId=14&appliesTo=Budget&includeHistorical=true")]
    public async Task GetAllocatableDocumentsAsync_SendsCustomerLineAndHistoricalFlag(string appliesTo, bool includeHistorical, string expectedUri)
    {
        var handler = new RecordingHandler(HttpStatusCode.OK,
            "[{\"documentKind\":\"Invoice\",\"documentId\":9,\"description\":\"Factura A 0002-00000009\",\"total\":121,\"outstanding\":100,\"status\":\"Partial\"}]");
        var service = CreateService(handler);

        var result = await service.GetAllocatableDocumentsAsync(14, appliesTo, includeHistorical);

        handler.Method.Should().Be(HttpMethod.Get);
        handler.RequestUri.Should().Be(expectedUri);
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Outstanding.Should().Be(100m);
    }

    [Fact]
    public async Task GetReceivableDocumentAsync_SendsKindAndId_AndReturnsNullWhenNotFound()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK,
            "{\"documentKind\":\"DebitNote\",\"documentId\":12,\"outstanding\":30.5,\"status\":\"Pending\"}");
        var document = await CreateService(handler).GetReceivableDocumentAsync("DebitNote", 12);

        handler.Method.Should().Be(HttpMethod.Get);
        handler.RequestUri.Should().Be("/api/receivables/DebitNote/12");
        document!.Outstanding.Should().Be(30.5m);
        document.Status.Should().Be("Pending");

        var missing = await CreateService(new RecordingHandler(HttpStatusCode.NotFound, "{\"error\":\"Comprobante no encontrado\"}"))
            .GetReceivableDocumentAsync("Quote", 99);
        missing.Should().BeNull();
    }

    [Fact]
    public async Task AllocatePaymentAsync_PostsAllocationsToPaymentRoute()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, PaymentDetailJson);

        var result = await CreateService(handler).AllocatePaymentAsync(7, new List<CreatePaymentAllocationDto>
        {
            new() { DocumentKind = "Invoice", DocumentId = 9, Amount = 25.5m }
        });

        handler.Method.Should().Be(HttpMethod.Post);
        handler.RequestUri.Should().Be("/api/payments/7/allocations");
        var allocation = handler.Body!.RootElement.GetProperty("allocations").EnumerateArray().Should().ContainSingle().Which;
        allocation.GetProperty("documentKind").GetString().Should().Be("Invoice");
        allocation.GetProperty("documentId").GetInt32().Should().Be(9);
        allocation.GetProperty("amount").GetDecimal().Should().Be(25.5m);
        result.IsSuccess.Should().BeTrue();
        result.Value!.UnallocatedAmount.Should().Be(40m);
        result.Value.AllocatedAmount.Should().Be(60m);
        result.Value.Allocations.Should().ContainSingle().Which.DocumentDescription.Should().Be("Factura A 0002-00000009");
    }

    [Fact]
    public async Task ReversePaymentAllocationAsync_PostsReasonToReverseRoute()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, PaymentDetailJson);

        var result = await CreateService(handler).ReversePaymentAllocationAsync(7, 3, "Error de carga");

        handler.Method.Should().Be(HttpMethod.Post);
        handler.RequestUri.Should().Be("/api/payments/7/allocations/3/reverse");
        handler.Body!.RootElement.GetProperty("reason").GetString().Should().Be("Error de carga");
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreatePaymentAsync_SendsAllocationsAndIdempotencyKey()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created, PaymentDetailJson);
        var payment = new CreatePaymentDto
        {
            CustomerId = 14, BranchId = 3, AppliesTo = "Billing",
            Details = new() { new CreatePaymentDetailDto { PaymentMethodId = 1, Amount = 100m } },
            Allocations = new() { new CreatePaymentAllocationDto { DocumentKind = "Invoice", DocumentId = 9, Amount = 60m } }
        };

        var result = await CreateService(handler).CreatePaymentAsync(payment, "key-1");

        handler.Method.Should().Be(HttpMethod.Post);
        handler.RequestUri.Should().Be("/api/payments");
        handler.IdempotencyKey.Should().Be("key-1");
        var allocation = handler.Body!.RootElement.GetProperty("allocations").EnumerateArray().Should().ContainSingle().Which;
        allocation.GetProperty("documentKind").GetString().Should().Be("Invoice");
        allocation.GetProperty("documentId").GetInt32().Should().Be(9);
        allocation.GetProperty("amount").GetDecimal().Should().Be(60m);
        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentNumber.Should().Be(55);
    }

    [Fact]
    public async Task MutatingCalls_OnBadRequest_SurfaceApiErrorText()
    {
        const string body = "{\"error\":\"El comprobante no pertenece al cliente del pago\",\"errors\":[\"x\"]}";
        var allocation = new List<CreatePaymentAllocationDto> { new() { DocumentKind = "Invoice", DocumentId = 9, Amount = 1m } };

        var create = await CreateService(new RecordingHandler(HttpStatusCode.BadRequest, body))
            .CreatePaymentAsync(new CreatePaymentDto { Allocations = allocation }, "key-2");
        var allocate = await CreateService(new RecordingHandler(HttpStatusCode.BadRequest, body)).AllocatePaymentAsync(7, allocation);
        var reverse = await CreateService(new RecordingHandler(HttpStatusCode.BadRequest, "{\"error\":\"La imputación ya está revertida\"}"))
            .ReversePaymentAllocationAsync(7, 3, "motivo");
        var documents = await CreateService(new RecordingHandler(HttpStatusCode.BadRequest, "{\"error\":\"AppliesTo debe ser Billing o Budget\"}"))
            .GetAllocatableDocumentsAsync(14, "Other", false);

        create.IsSuccess.Should().BeFalse();
        create.Value.Should().BeNull();
        create.Error.Should().Be("El comprobante no pertenece al cliente del pago");
        allocate.Error.Should().Be("El comprobante no pertenece al cliente del pago");
        reverse.IsSuccess.Should().BeFalse();
        reverse.Error.Should().Be("La imputación ya está revertida");
        documents.IsSuccess.Should().BeFalse();
        documents.Error.Should().Be("AppliesTo debe ser Billing o Budget");
    }

    [Fact]
    public void Picker_CheckingDocumentDefaultsAmountToMinOfOutstandingAndRemaining_AndComputesTotals()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(150m);
        state.SetDocuments(new[] { Document("Invoice", 1, 100m), Document("Invoice", 2, 80m) });

        state.SetSelected(state.Rows[0], true);
        state.Rows[0].Amount.Should().Be(100m, "outstanding is below the remaining amount");
        state.SetSelected(state.Rows[1], true);
        state.Rows[1].Amount.Should().Be(50m, "only 50 remain after the first document");

        state.TotalAllocated.Should().Be(150m);
        state.UnallocatedAmount.Should().Be(0m);
        state.IsValid.Should().BeTrue();
        state.ToAllocations().Should().BeEquivalentTo(new[]
        {
            new CreatePaymentAllocationDto { DocumentKind = "Invoice", DocumentId = 1, Amount = 100m },
            new CreatePaymentAllocationDto { DocumentKind = "Invoice", DocumentId = 2, Amount = 50m }
        });

        state.SetSelected(state.Rows[0], false);
        state.TotalAllocated.Should().Be(50m);
        state.UnallocatedAmount.Should().Be(100m);
        state.ToAllocations().Should().ContainSingle().Which.DocumentId.Should().Be(2);
    }

    [Fact]
    public void Picker_NoSelection_IsValidWithWholeAmountOnAccount()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(70m);
        state.SetDocuments(new[] { Document("Quote", 4, 20m) });

        state.TotalAllocated.Should().Be(0m);
        state.UnallocatedAmount.Should().Be(70m);
        state.IsValid.Should().BeTrue();
        state.ToAllocations().Should().BeEmpty();
    }

    [Fact]
    public void Picker_BlocksSumAboveAvailableAmount()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(100m);
        state.SetDocuments(new[] { Document("Invoice", 1, 80m), Document("Invoice", 2, 80m) });
        state.SetSelected(state.Rows[0], true);
        state.SetSelected(state.Rows[1], true);

        state.SetAmount(state.Rows[1], 30m);

        state.TotalAllocated.Should().Be(110m);
        state.UnallocatedAmount.Should().Be(-10m);
        state.IsValid.Should().BeFalse();
        state.Errors.Should().Contain("El total imputado supera el importe disponible.");
    }

    [Fact]
    public void Picker_BlocksAmountAboveOutstanding_AndNonPositiveAmount()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(500m);
        state.SetDocuments(new[] { Document("DebitNote", 1, 40m, "Nota de Débito A 0002-00000001"), Document("Invoice", 2, 80m, "Factura A 0002-00000002") });
        state.SetSelected(state.Rows[0], true);
        state.SetSelected(state.Rows[1], true);

        state.SetAmount(state.Rows[0], 40.01m);
        state.SetAmount(state.Rows[1], 0m);

        state.IsValid.Should().BeFalse();
        state.Errors.Should().Contain("El importe imputado a Nota de Débito A 0002-00000001 supera su saldo pendiente.");
        state.Errors.Should().Contain("El importe imputado a Factura A 0002-00000002 debe ser mayor a cero.");

        state.SetAmount(state.Rows[0], 40m);
        state.SetAmount(state.Rows[1], 10m);
        state.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Picker_PreselectsDocumentByKindAndId_WithMinOfOutstandingAndAvailable()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(60m);
        state.SetDocuments(new[] { Document("Invoice", 1, 100m), Document("Quote", 1, 100m) });

        state.TryPreselect("quote", 1).Should().BeTrue();

        state.Rows[0].IsSelected.Should().BeFalse("kind must match as well as id");
        state.Rows[1].IsSelected.Should().BeTrue();
        state.Rows[1].Amount.Should().Be(60m);
        state.UnallocatedAmount.Should().Be(0m);
        state.TryPreselect("Invoice", 99).Should().BeFalse();
    }

    [Fact]
    public void Picker_ContainsMatchesKindAndIdWithoutSelecting()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(60m);
        state.SetDocuments(new[] { Document("Invoice", 1, 100m) });

        state.Contains("invoice", 1).Should().BeTrue();
        state.Contains("Quote", 1).Should().BeFalse("kind must match as well as id");
        state.Contains("Invoice", 2).Should().BeFalse();
        state.HasSelection.Should().BeFalse("Contains only inspects the list");
    }

    [Fact]
    public void Picker_ReloadingDocumentsKeepsSelectionOnlyForListedDocuments()
    {
        var state = new AllocationPickerState();
        state.SetAvailableAmount(100m);
        state.SetDocuments(new[] { Document("Invoice", 1, 30m), Document("Invoice", 2, 30m) });
        state.SetSelected(state.Rows[0], true);
        state.SetSelected(state.Rows[1], true);

        state.SetDocuments(new[] { Document("Invoice", 2, 30m), Document("Invoice", 3, 30m) });

        state.Rows.Should().HaveCount(2);
        state.ToAllocations().Should().ContainSingle().Which.DocumentId.Should().Be(2);

        state.Clear();
        state.Rows.Should().BeEmpty();
        state.TotalAllocated.Should().Be(0m);
    }

    [Theory]
    [InlineData("Pending", "Pendiente")]
    [InlineData("Partial", "Parcial")]
    [InlineData("Paid", "Pagado")]
    [InlineData("Unknown", "Sin determinar")]
    public void StatusLabel_MapsSettlementStatusToSpanish(string status, string expected)
    {
        SettlementStatusLabel.For(status).Should().Be(expected);
    }

    private static ReceivableDocumentDto Document(string kind, int id, decimal outstanding, string? description = null) => new()
    {
        DocumentKind = kind, DocumentId = id, Description = description ?? $"{kind} {id}",
        Total = outstanding, Outstanding = outstanding, Status = "Pending"
    };

    private static ApiService CreateService(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") }, NullLogger<ApiService>.Instance);

    private sealed class RecordingHandler(HttpStatusCode statusCode, string responseBody) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? RequestUri { get; private set; }
        public string? IdempotencyKey { get; private set; }
        public JsonDocument? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri?.PathAndQuery;
            IdempotencyKey = request.Headers.TryGetValues("Idempotency-Key", out var values) ? values.Single() : null;
            if (request.Content != null)
                Body = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
