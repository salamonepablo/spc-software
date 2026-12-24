using System.Net;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;
using SPC.Shared.Errors;

namespace SPC.API.Security;

internal static class ApiHardening
{
    private const string WebCorsPolicy = "ConfiguredWebOrigins";
    private const string OriginsPath = "Security:Cors:AllowedOrigins";
    private const string ProxiesPath = "Security:ForwardedHeaders:KnownProxies";
    private const string HttpsPortPath = "Security:HttpsPort";

    public static void AddApiHardening(this WebApplicationBuilder builder)
    {
        builder.Services.AddCors();
        builder.Services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var origins = ReadList(configuration, OriginsPath, ParseOrigin);
            options.AddPolicy(WebCorsPolicy, policy => policy.WithOrigins(origins).AllowAnyMethod().AllowAnyHeader());
        });
        builder.Services.AddOptions<HttpsRedirectionOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var httpsPort = configuration.GetValue<int?>(HttpsPortPath) ?? 443;
            if (httpsPort is < 1 or > 65535)
                throw new InvalidOperationException($"{HttpsPortPath} must be a port between 1 and 65535.");

            options.HttpsPort = httpsPort;
        });

        // The API owns proxy trust. Do not let hosting integration enable permissive implicit forwarding.
        builder.Services.PostConfigure<ForwardedHeadersOptions>(options => options.ForwardedHeaders = ForwardedHeaders.None);
    }

    public static void UseApiHardening(this WebApplication app)
    {
        // Validate the final configuration before startup migrations run.
        _ = app.Services.GetRequiredService<IOptions<CorsOptions>>().Value;
        _ = app.Services.GetRequiredService<IOptions<HttpsRedirectionOptions>>().Value;
        var enforceTransport = !app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing");
        var proxies = ReadList(app.Configuration, ProxiesPath, ParseProxy);
        if (proxies.Length > 0)
        {
            var forwarding = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                ForwardLimit = 1
            };
            forwarding.KnownIPNetworks.Clear();
            forwarding.KnownProxies.Clear();
            foreach (var proxy in proxies)
                forwarding.KnownProxies.Add(proxy);

            // Missing peer identity is not evidence that the sender is trusted.
            app.UseWhen(context => context.Connection.RemoteIpAddress is not null,
                branch => branch.UseForwardedHeaders(forwarding));
        }

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler(errors =>
            {
                if (enforceTransport) errors.UseHsts();
                errors.Run(context => Results.Json(new { error = "An unexpected error occurred.", code = BusinessErrorCodes.Unexpected },
                    statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context));
            });
        }

        if (enforceTransport)
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        app.UseRouting();
        app.UseCors(WebCorsPolicy);
    }

    private static T[] ReadList<T>(IConfiguration configuration, string path, Func<string, string, T> parse) =>
        configuration.GetSection(path).GetChildren()
            .Where(item => !string.IsNullOrEmpty(item.Value))
            .Select(item => parse(item.Value!, item.Path))
            .ToArray();

    private static string ParseOrigin(string value, string path)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.HostNameType is UriHostNameType.Unknown or UriHostNameType.Basic
            || uri.UserInfo.Length != 0
            || !string.Equals(value, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{path} must be an exact HTTP(S) origin (scheme, host and optional port).");
        }

        return value;
    }

    private static IPAddress ParseProxy(string value, string path)
    {
        if (!IPAddress.TryParse(value, out var address))
            throw new InvalidOperationException($"{path} must be a single proxy IP address.");

        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }
}
