using Microsoft.AspNetCore.Authorization;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

/// <summary>
/// Endpoint convention for business routes (S4): GET/HEAD require ReadAccess, every other method requires WriteAccess.
/// Applied to a route group, so every route mapped inside it (including nested groups) inherits the rule.
/// </summary>
public static class BusinessEndpointAuthorization
{
    public static TBuilder RequireBusinessAuthorization<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.Add(endpoint =>
        {
            var methods = endpoint.Metadata.OfType<IHttpMethodMetadata>().LastOrDefault()?.HttpMethods;
            var readOnly = methods is { Count: > 0 } && methods.All(IsReadMethod);
            endpoint.Metadata.Add(new AuthorizeAttribute(readOnly ? Policies.ReadAccess : Policies.WriteAccess));
        });

        return builder;
    }

    private static bool IsReadMethod(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
}
