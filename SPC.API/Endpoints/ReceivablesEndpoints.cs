using SPC.API.Services;
using SPC.Shared.Errors;

namespace SPC.API.Endpoints;

/// <summary>
/// Endpoint module for receivable document settlement queries (read-only).
/// </summary>
public static class ReceivablesEndpoints
{
    public static IEndpointRouteBuilder MapReceivablesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/receivables").WithTags("Receivables");

        group.MapGet("/{kind}/{id:int}", async (string kind, int id, IReceivableDocumentQueryService documentQueryService) =>
        {
            if (!ReceivableDocumentFormat.TryParseKind(kind, out var documentKind))
                return Results.BadRequest(BusinessErrorResponses.Of($"Tipo de comprobante no válido: {kind}", BusinessErrorCodes.ReceivableKindInvalid, kind));

            var document = await documentQueryService.GetAsync(documentKind, id);
            return document != null ? Results.Ok(document) : Results.NotFound(BusinessErrorResponses.Of("Comprobante no encontrado", BusinessErrorCodes.ReceivableNotFound));
        })
        .WithName("GetReceivableDocument")
        .WithDescription("Returns the outstanding balance and settlement status of a receivable document");

        return app;
    }
}
