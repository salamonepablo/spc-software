using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using SPC.Shared.Security;
using SPC.Web.Security;

namespace SPC.Web.Localization;

/// <summary>
/// Request culture (Culture and UICulture) for the Web and, through the same request, for the interactive circuit:
/// stored user preference, then culture cookie, then Accept-Language, then es-AR.
/// </summary>
public static class RequestLocalizationExtensions
{
    public static IServiceCollection AddSpcLocalization(this IServiceCollection services)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(UiCultures.Default);
            options.SupportedCultures = UiCultures.Supported.ToList();
            options.SupportedUICultures = UiCultures.Supported.ToList();
            options.RequestCultureProviders =
            [
                new UserLanguageClaimProvider(),
                new CookieRequestCultureProvider(),
                new BrowserLanguageProvider()
            ];
        });
        services.AddMemoryCache();
        services.AddSingleton<SessionLanguageChecks>();
        return services;
    }

    public static IApplicationBuilder UseSpcLocalization(this IApplicationBuilder app)
    {
        // Before request localization, so a refreshed language claim applies to the current request.
        app.UseMiddleware<SessionLanguageRefreshMiddleware>();
        return app.UseRequestLocalization();
    }
}

/// <summary>
/// Language stored on the user, carried in the session cookie as claim <see cref="WebClaimTypes.Language"/>.
/// </summary>
public sealed class UserLanguageClaimProvider : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var language = httpContext.User.FindFirst(WebClaimTypes.Language)?.Value;
        return Task.FromResult(SupportedLanguages.TryNormalize(language, out var canonical)
            ? new ProviderCultureResult(canonical!)
            : null);
    }
}

/// <summary>
/// Accept-Language by language prefix, highest quality first: "en-GB" and "es-ES" map to the supported culture of the
/// same language (en-US, es-AR, and any language added to <see cref="SupportedLanguages.All"/>).
/// </summary>
public sealed class BrowserLanguageProvider : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var languages = httpContext.Request.GetTypedHeaders().AcceptLanguage;
        var match = languages
            .Where(language => language.Quality is null or > 0)
            .OrderByDescending(language => language.Quality ?? 1)
            .Select(language => UiCultures.Match(language.Value.Value))
            .FirstOrDefault(culture => culture is not null);
        return Task.FromResult(match is null ? null : new ProviderCultureResult(match.Name));
    }
}

/// <summary>
/// The culture cookie of ASP.NET Core request localization, written when the language is known.
/// </summary>
public static class CultureCookie
{
    public static void Write(HttpContext http, string? language, bool secure)
    {
        if (!SupportedLanguages.TryNormalize(language, out var canonical))
        {
            http.Response.Cookies.Delete(CookieRequestCultureProvider.DefaultCookieName, Options(secure));
            return;
        }

        http.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(canonical!)),
            Options(secure));
    }

    public static bool IsSecure(HttpContext http) =>
        !http.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment() || http.Request.IsHttps;

    private static CookieOptions Options(bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        MaxAge = TimeSpan.FromDays(365),
        IsEssential = true
    };
}
