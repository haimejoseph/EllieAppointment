using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Api;

/// <summary>
/// The HTTP API. Web hosts it today; a separate API host can later call the same two methods.
/// </summary>
public static class EllieApi
{
    public const string HealthPath = "/health";

    public static IServiceCollection AddEllieApi(this IServiceCollection services)
    {
        services.AddHealthChecks();
        return services;
    }

    /// <summary>
    /// Maps the API endpoints. <c>/health</c> answers 200 "Healthy" or 503 "Unhealthy" from the registered
    /// health checks, never with details, and needs no sign-in so uptime monitors can call it.
    /// </summary>
    public static IEndpointRouteBuilder MapEllieApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(HealthPath).AllowAnonymous();
        return endpoints;
    }
}
