using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace SPC.Web.Security;

/// <summary>
/// Non-page endpoints of the Web session: logout and the PDF proxy (S5).
/// </summary>
public static class WebSecurityEndpoints
{
    public static IEndpointRouteBuilder MapWebSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        // Anonymous so a stale or expired cookie can still log out; the antiforgery token is always required.
        app.MapPost("/logout", async (HttpContext http, IAntiforgery antiforgery, WebLoginService login, CancellationToken ct) =>
            {
                if (!await antiforgery.IsRequestValidAsync(http))
                {
                    // A repeated click after the session already ended carries a token bound to the old user.
                    // Nothing is left to log out, so land on the login page instead of a 400 re-executed as /not-found.
                    if (http.User.Identity?.IsAuthenticated != true)
                    {
                        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        return Results.Redirect(WebLoginService.LoginPath);
                    }

                    return Results.BadRequest();
                }

                await login.SignOutAsync(http, ct);
                return Results.Redirect(WebLoginService.LoginPath);
            })
            .AllowAnonymous()
            .DisableAntiforgery();

        var print = app.MapGroup("/print").RequireAuthorization();

        print.MapGet("/delivery-notes/{id:int}", async (int id, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyAsync(http, await pdfs.GetDeliveryNotePdfAsync(id, download == true, ct), ct));

        print.MapGet("/payments/{id:int}/receipt", async (int id, string? format, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyAsync(http, await pdfs.GetPaymentReceiptPdfAsync(id, string.IsNullOrWhiteSpace(format) ? "Official" : format, download == true, ct), ct));

        return app;
    }

    private static async Task<IResult> ProxyAsync(HttpContext http, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized:
                    // BearerTokenHandler already ended the server-side session.
                    return Results.Challenge();
                case HttpStatusCode.Forbidden:
                    return Results.Forbid();
                case HttpStatusCode.NotFound:
                    return Results.NotFound();
            }

            if (!response.IsSuccessStatusCode)
            {
                return Results.StatusCode(StatusCodes.Status502BadGateway);
            }

            http.Response.StatusCode = StatusCodes.Status200OK;
            http.Response.ContentType = response.Content.Headers.ContentType?.ToString() ?? "application/pdf";
            if (response.Content.Headers.ContentDisposition is { } disposition)
            {
                http.Response.Headers.ContentDisposition = disposition.ToString();
            }

            if (response.Content.Headers.ContentLength is { } length)
            {
                http.Response.ContentLength = length;
            }

            http.Response.Headers.CacheControl = "no-store";
            await response.Content.CopyToAsync(http.Response.Body, cancellationToken);
            return Results.Empty;
        }
    }
}
