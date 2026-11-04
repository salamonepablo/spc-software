using Microsoft.AspNetCore.Components.Server.Circuits;

namespace SPC.Web.Security;

/// <summary>
/// Exposes the services of the Blazor circuit that triggered the current call. <see cref="IHttpClientFactory"/>
/// builds message handlers in its own DI scope, so a handler cannot inject circuit-scoped services directly
/// (pattern from the Blazor docs "Access server-side Blazor services from a different DI scope").
/// </summary>
public sealed class CircuitServicesAccessor
{
    private static readonly AsyncLocal<IServiceProvider?> CurrentServices = new();

    public IServiceProvider? Services
    {
        get => CurrentServices.Value;
        set => CurrentServices.Value = value;
    }
}

/// <summary>
/// Publishes the circuit's service provider to <see cref="CircuitServicesAccessor"/> for every inbound activity
/// (UI events, JS interop, root component updates).
/// </summary>
public sealed class ServicesAccessorCircuitHandler(IServiceProvider services, CircuitServicesAccessor accessor) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            accessor.Services = services;
            try
            {
                await next(context);
            }
            finally
            {
                accessor.Services = null;
            }
        };
}
