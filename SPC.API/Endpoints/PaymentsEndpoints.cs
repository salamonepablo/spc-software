using SPC.API.Contracts.Payments;
using SPC.API.Services;
using SPC.Shared.Models;

namespace SPC.API.Endpoints;

public static class PaymentsEndpoints
{
    public static IEndpointRouteBuilder MapPaymentsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/payments").WithTags("Payments");
        var legacyGroup = app.MapGroup("/api/pagos").WithTags("Payments");
        MapPaymentRoutes(group, true);
        MapPaymentRoutes(legacyGroup, false);
        return app;
    }

    private static void MapPaymentRoutes(RouteGroupBuilder group, bool includeMetadata)
    {
        var create = group.MapPost("/", async (
            CreatePaymentRequest request,
            HttpRequest httpRequest,
            IPaymentCommandService commandService) =>
        {
            if (!httpRequest.Headers.TryGetValue("Idempotency-Key", out var header) || string.IsNullOrWhiteSpace(header))
                return Results.BadRequest(new { error = "Idempotency-Key es requerido" });

            try
            {
                var result = await commandService.CreateAsync(request, header.ToString());
                return result.IsReplay
                    ? Results.Ok(result.Payment)
                    : Results.Created($"/api/payments/{result.Payment.PaymentNumber}?branchId={result.Payment.BranchId}", result.Payment);
            }
            catch (PaymentIdempotencyConflictException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
            catch (PaymentAllocationValidationException ex)
            {
                return Results.BadRequest(new { error = ex.Message, errors = ex.Errors });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        if (includeMetadata)
            create.WithName("CreatePayment").WithDescription("Creates an idempotent customer payment");

        var allocatable = group.MapGet("/allocatable-documents", async (
            int? customerId,
            string? appliesTo,
            bool? includeHistorical,
            IReceivableDocumentQueryService documentQueryService) =>
        {
            if (!customerId.HasValue)
                return Results.BadRequest(new { error = "customerId es requerido" });
            if (!TryParseLine(appliesTo, out var line))
                return Results.BadRequest(new { error = "AppliesTo debe ser Billing o Budget" });

            return Results.Ok(await documentQueryService.GetAllocatableDocumentsAsync(customerId.Value, line, includeHistorical ?? false));
        });

        if (includeMetadata)
            allocatable.WithName("GetAllocatablePaymentDocuments").WithDescription("Returns open receivable documents of a customer for a payment line");

        group.MapGet("/search", async ([AsParameters] PaymentSearchRequest request, IPaymentQueryService queryService) =>
        {
            try { return Results.Ok(await queryService.SearchAsync(request)); }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        var detail = group.MapGet("/{paymentNumber:long}", async (
            long paymentNumber,
            int? customerId,
            int? branchId,
            IPaymentQueryService queryService) =>
        {
            var payment = await queryService.GetByPaymentNumberAsync(paymentNumber, customerId, branchId);
            return payment != null ? Results.Ok(payment) : Results.NotFound(new { error = "Pago no encontrado" });
        });

        if (includeMetadata)
            detail.WithName("GetPaymentByNumber").WithDescription("Returns a payment detail using customer or branch context when required");

        var receiptPdf = group.MapGet("/{id:int}/receipt/pdf", (
            int id,
            string? format,
            IPaymentReceiptQueryService query,
            IPaymentReceiptPdfService pdf,
            HttpContext context,
            CancellationToken cancellationToken) =>
            CreateReceiptPdfAsync(id, format, download: false, query, pdf, context, cancellationToken));

        var receiptDownload = group.MapGet("/{id:int}/receipt/pdf/download", (
            int id,
            string? format,
            IPaymentReceiptQueryService query,
            IPaymentReceiptPdfService pdf,
            HttpContext context,
            CancellationToken cancellationToken) =>
            CreateReceiptPdfAsync(id, format, download: true, query, pdf, context, cancellationToken));

        if (includeMetadata)
        {
            receiptPdf.WithName("ViewPaymentReceiptPdf").WithDescription("Returns the receipt PDF inline; format is Official or X (default by line)");
            receiptDownload.WithName("DownloadPaymentReceiptPdf").WithDescription("Returns the receipt PDF as an attachment; format is Official or X (default by line)");
        }

            group.MapPost("/{id:int}/anular", async (
                int id,
                VoidPaymentRequest request,
                HttpRequest httpRequest,
                IPaymentCommandService commandService) =>
            {
                try
                {
                    var idempotencyKey = httpRequest.Headers.TryGetValue("Idempotency-Key", out var header)
                        ? header.ToString()
                        : string.Empty;
                    return Results.Ok(await commandService.VoidAsync(id, request.Reason, idempotencyKey));
                }
                catch (KeyNotFoundException ex)
                {
                    return Results.NotFound(new { error = ex.Message });
                }
                catch (InvalidOperationException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            });

        var allocate = group.MapPost("/{id:int}/allocations", (
            int id,
            AllocatePaymentRequest request,
            IPaymentCommandService commandService) =>
            ExecuteAllocationCommandAsync(() => commandService.AllocateAsync(id, request)));

        if (includeMetadata)
            allocate.WithName("AllocatePayment").WithDescription("Allocates the unallocated remainder of a payment to receivable documents");

        var reverse = group.MapPost("/{id:int}/allocations/{allocationId:int}/reverse", (
            int id,
            int allocationId,
            ReversePaymentAllocationRequest request,
            IPaymentCommandService commandService) =>
            ExecuteAllocationCommandAsync(() => commandService.ReverseAllocationAsync(id, allocationId, request.Reason)));

        if (includeMetadata)
            reverse.WithName("ReversePaymentAllocation").WithDescription("Reverses one payment allocation with a reason, keeping it for traceability");
    }

    private static async Task<IResult> CreateReceiptPdfAsync(
        int id,
        string? format,
        bool download,
        IPaymentReceiptQueryService query,
        IPaymentReceiptPdfService pdf,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var requestedFormat = ReceiptFormat.Official;
        if (format != null && !PaymentReceiptLayout.TryParseFormat(format, out requestedFormat))
            return Results.BadRequest(new { error = "format debe ser Official o X" });

        var receipt = await query.GetByIdAsync(id, cancellationToken);
        if (receipt == null)
            return Results.NotFound(new { error = "Pago no encontrado" });

        var effectiveFormat = format == null ? PaymentReceiptLayout.DefaultFormatFor(receipt.AppliesTo) : requestedFormat;
        var fileName = $"recibo-{receipt.FormattedNumber}.pdf";
        var bytes = pdf.Create(receipt, effectiveFormat);
        if (download)
            return Results.File(bytes, "application/pdf", fileName);
        context.Response.Headers.ContentDisposition = $"inline; filename={fileName}";
        return Results.File(bytes, "application/pdf");
    }

    private static async Task<IResult> ExecuteAllocationCommandAsync(Func<Task<PaymentDetailResponse>> command)
    {
        try
        {
            return Results.Ok(await command());
        }
        catch (KeyNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (PaymentAllocationValidationException ex)
        {
            return Results.BadRequest(new { error = ex.Message, errors = ex.Errors });
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static bool TryParseLine(string? value, out AccountLineType line)
    {
        line = default;
        if (string.Equals(value?.Trim(), "Billing", StringComparison.OrdinalIgnoreCase))
            line = AccountLineType.Billing;
        else if (string.Equals(value?.Trim(), "Budget", StringComparison.OrdinalIgnoreCase))
            line = AccountLineType.Budget;
        else
            return false;
        return true;
    }
}
