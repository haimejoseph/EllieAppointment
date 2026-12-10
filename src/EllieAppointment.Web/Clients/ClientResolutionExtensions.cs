using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Hosting;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Serilog.Core;

namespace EllieAppointment.Web.Clients;

public static class ClientResolutionExtensions
{
    public const string HostingSection = "Hosting";

    /// <summary>
    /// The product's addresses come from configuration (<c>Hosting:RootDomain</c>, <c>Hosting:AdminHost</c>).
    /// </summary>
    public static IServiceCollection AddClientResolution(this IServiceCollection services)
    {
        services.AddSingleton(serviceProvider =>
        {
            var section = serviceProvider.GetRequiredService<IConfiguration>().GetSection(HostingSection);
            return new HostSettings(Required(section, "RootDomain"), Required(section, "AdminHost"));
        });
        services.AddSingleton<ClientHostResolver>();

        services.AddScoped<ClientContext>();
        services.AddScoped<IClientContext>(serviceProvider => serviceProvider.GetRequiredService<ClientContext>());
        services.AddScoped<CircuitHandler, ClientCircuitHandler>();

        services.AddHttpContextAccessor();
        services.AddSingleton<ILogEventEnricher, ClientLogEnricher>();
        services.AddSingleton<ILogEventEnricher, SafeRequestPathEnricher>();

        return services;
    }

    /// <summary>Resolves the client for each request. Place it after authentication.</summary>
    public static IApplicationBuilder UseClientResolution(this IApplicationBuilder app)
    {
        // Fail at startup, not on the first request, when the addresses are not configured.
        app.ApplicationServices.GetRequiredService<HostSettings>();

        return app.UseMiddleware<ClientResolutionMiddleware>();
    }

    private static string Required(IConfigurationSection section, string key) =>
        section[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Configuration value '{HostingSection}:{key}' is not set.");
}
