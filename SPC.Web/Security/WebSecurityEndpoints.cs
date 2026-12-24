using System.Globalization;
using System.Net;
using System.Text;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Localization;
using SPC.Shared.Security;
using SPC.Web.Localization;
using SPC.Web.Services;
using SPC.Web.Services.Auth;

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

        // Called right after the user saved a language in "Mi cuenta" (full page load): refreshes the language claim of
        // the session cookie from the API (never from the query string) and sets the culture cookie.
        app.MapGet("/account/language", async (
                string? returnUrl, HttpContext http, IAccountApi account, CancellationToken ct) =>
            {
                var target = LocalReturnUrl.Sanitize(returnUrl);
                var current = await account.GetCurrentUserAsync(ct);
                if (!current.IsSuccess || current.Value is null)
                {
                    return Results.Redirect(target);
                }

                var language = SupportedLanguages.TryNormalize(current.Value.PreferredLanguage, out var canonical) ? canonical : null;
                await LanguageClaim.ApplyAsync(http, language);
                return Results.Redirect(target);
            })
            .RequireAuthorization();

        // Language selector of the top bar and the login page (plain form post, no script). Signed-in users save the
        // language through the API and then take the same full-reload flow as "Mi cuenta"; a failed save returns to the page with a
        // notice flag; anonymous users only get the culture cookie and the picked-language marker.
        app.MapPost("/language", async (HttpContext http, IAntiforgery antiforgery, IAccountApi account, CancellationToken ct) =>
            {
                if (!await antiforgery.IsRequestValidAsync(http))
                {
                    return Results.BadRequest();
                }

                var form = await http.Request.ReadFormAsync(ct);
                var target = LocalReturnUrl.Sanitize(form["returnUrl"]);
                if (!SupportedLanguages.TryNormalize(form["language"], out var language))
                {
                    return Results.Redirect(target);
                }

                if (http.User.Identity?.IsAuthenticated == true)
                {
                    var saved = await account.SetPreferredLanguageAsync(language, ct);
                    return Results.Redirect(saved.IsSuccess
                        ? $"/account/language?returnUrl={Uri.EscapeDataString(target)}"
                        : LanguageReturnUrl.WithFlag(target));
                }

                CultureCookie.Write(http, language, CultureCookie.IsSecure(http));
                // Marks the choice as made in this browser session so a sign-in right after can save it as the preference.
                PickedLanguageCookie.Write(http, language!, CultureCookie.IsSecure(http));
                return Results.Redirect(target);
            })
            .AllowAnonymous()
            .DisableAntiforgery();

        var print = app.MapGroup("/print").RequireAuthorization();

        print.MapGet("/delivery-notes/{id:int}", async (int id, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyAsync(http, await pdfs.GetDeliveryNotePdfAsync(id, download == true, ct), ct));

        print.MapGet("/payments/{id:int}/receipt", async (int id, string? format, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyAsync(http, await pdfs.GetPaymentReceiptPdfAsync(id, string.IsNullOrWhiteSpace(format) ? "Official" : format, download == true, ct), ct));

        // Invoices and notes without CAE (409) and unknown documents (404) answer with a small translated page, not a PDF.
        print.MapGet("/invoices/{id:int}", async (int id, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyDocumentAsync(http, await pdfs.GetInvoicePdfAsync(id, download == true, ct), "/invoices", ct));

        print.MapGet("/credit-notes/{id:int}", async (int id, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyDocumentAsync(http, await pdfs.GetCreditNotePdfAsync(id, download == true, ct), "/current-account", ct));

        print.MapGet("/debit-notes/{id:int}", async (int id, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyDocumentAsync(http, await pdfs.GetDebitNotePdfAsync(id, download == true, ct), "/current-account", ct));

        print.MapGet("/quotes/{id:int}", async (int id, bool? download, IDocumentPdfClient pdfs, HttpContext http, CancellationToken ct) =>
            await ProxyDocumentAsync(http, await pdfs.GetQuotePdfAsync(id, download == true, ct), "/quotes", ct));

        return app;
    }

    private static async Task<IResult> ProxyDocumentAsync(HttpContext http, HttpResponseMessage response, string backRoute, CancellationToken cancellationToken)
    {
        if (response.StatusCode is not (HttpStatusCode.Conflict or HttpStatusCode.NotFound))
        {
            return await ProxyAsync(http, response, cancellationToken);
        }

        using (response)
        {
            var services = http.RequestServices;
            var texts = services.GetRequiredService<IStringLocalizer<InvoicesResource>>();
            var errors = services.GetRequiredService<IStringLocalizer<BusinessErrorsResource>>();
            var error = BusinessApiError.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var message = error is null && response.StatusCode == HttpStatusCode.NotFound
                ? texts["Print_NotFound"].Value
                : BusinessErrorTexts.Message(errors, error, null);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Content(ErrorPage(texts, message, backRoute), "text/html; charset=utf-8", Encoding.UTF8, (int)response.StatusCode);
        }
    }

    private static string ErrorPage(IStringLocalizer<InvoicesResource> texts, string message, string backRoute)
    {
        var title = WebUtility.HtmlEncode(texts["Print_ErrorTitle"].Value);
        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return $"<!DOCTYPE html><html lang=\"{language}\"><head><meta charset=\"utf-8\"><title>{title} - SPC</title></head>" +
               "<body><main style=\"font-family:sans-serif;max-width:40rem;margin:3rem auto;padding:0 1rem\">" +
               $"<h1>{title}</h1><p role=\"alert\">{WebUtility.HtmlEncode(message)}</p>" +
               $"<p><a href=\"{backRoute}\">{WebUtility.HtmlEncode(texts["Print_Back"].Value)}</a></p></main></body></html>";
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
