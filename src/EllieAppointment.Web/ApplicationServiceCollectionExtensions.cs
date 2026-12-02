using EllieAppointment.Application.SuperAdmin;

namespace EllieAppointment.Web;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// The Application layer's handlers. Registered here because Application has no dependency-injection package.
    /// Scoped: a request or an interactive circuit gets its own.
    /// </summary>
    public static IServiceCollection AddApplicationHandlers(this IServiceCollection services)
    {
        services.AddScoped<CreateClientHandler>();
        services.AddScoped<ClientSettingsHandler>();
        services.AddScoped<ClientDomainsHandler>();
        services.AddScoped<ClientAccountsHandler>();
        return services;
    }
}
