using Microsoft.Net.Http.Headers;

namespace SPC.Web.Security;

// Explicit opt-out for public build assets only, not for routes guessed by file extension.
internal sealed class PublicWebAsset;

internal sealed class WebResponseHardening(RequestDelegate next)
{
    // Inline scripts (Blazor's import map) are allowed only with the per-request nonce; the existing pages
    // still use inline styles.
    internal static string HtmlPolicy(string nonce) =>
        "default-src 'self'; base-uri 'self'; object-src 'none'; frame-ancestors 'none'; " +
        $"form-action 'self'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; connect-src 'self'";

    public Task InvokeAsync(HttpContext context)
    {
        var publicAsset = context.GetEndpoint()?.Metadata.GetMetadata<PublicWebAsset>() is not null;
        var nonce = context.RequestServices.GetRequiredService<CspNonce>().Value;
        context.Response.OnStarting(() =>
        {
            var response = context.Response;
            response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
            response.Headers["Referrer-Policy"] = "no-referrer";
            if (response.ContentType is { } contentType
                && contentType.Split(';', 2)[0].Trim().Equals("text/html", StringComparison.OrdinalIgnoreCase))
            {
                response.Headers[HeaderNames.XFrameOptions] = "DENY";
                // Replace, not append: interactive server rendering adds its own "frame-ancestors 'self'" policy
                // and browsers enforce every CSP header, so the response must carry exactly this one.
                response.Headers[HeaderNames.ContentSecurityPolicy] = HtmlPolicy(nonce);
            }

            if (!publicAsset || response.Headers.ContainsKey(HeaderNames.SetCookie))
            {
                var headers = response.GetTypedHeaders();
                var cache = headers.CacheControl ?? new CacheControlHeaderValue();
                cache.NoStore = true;
                headers.CacheControl = cache;
            }

            return Task.CompletedTask;
        });
        return next(context);
    }
}
