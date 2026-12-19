using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace SPC.Web.Security;

internal static class WebProxyExtensions
{
    internal static void UseTrustedWebProxy(this WebApplication app)
    {
        var proxies = app.Configuration.GetSection("Security:ReverseProxy:KnownProxies").GetChildren().ToArray();
        if (proxies.Length == 0)
        {
            return;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
            RequireHeaderSymmetry = true
        };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        foreach (var proxy in proxies)
        {
            if (!IPAddress.TryParse(proxy.Value, out var address) ||
                address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
            {
                throw new InvalidOperationException("Security:ReverseProxy:KnownProxies must contain explicit proxy IP addresses.");
            }

            options.KnownProxies.Add(address);
        }

        app.UseForwardedHeaders(options);
    }
}
