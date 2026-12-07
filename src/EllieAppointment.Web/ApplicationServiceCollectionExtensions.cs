using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Web.Background;

namespace EllieAppointment.Web;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// The Application layer's handlers, and the background jobs that run them. Registered here because Application
    /// has no dependency-injection package. Scoped: a request or an interactive circuit gets its own.
    /// </summary>
    public static IServiceCollection AddApplicationHandlers(this IServiceCollection services)
    {
        services.AddScoped<CreateClientHandler>();
        services.AddScoped<ClientSettingsHandler>();
        services.AddScoped<ClientDomainsHandler>();
        services.AddScoped<ClientAccountsHandler>();
        services.AddScoped<OverdueClientsHandler>();
        services.AddScoped<PaymentsHandler>();
        services.AddScoped<PaymentsExport>();
        services.AddScoped<BranchAccess>();
        services.AddScoped<BranchesHandler>();
        services.AddScoped<BranchManagersHandler>();
        services.AddScoped<ServicesHandler>();
        services.AddScoped<StaffHandler>();
        services.AddScoped<SlotFinder>();
        services.AddScoped<BranchScheduleHandler>();
        services.AddScoped<StaffScheduleHandler>();
        services.AddHostedService<OverdueClientsJob>();
        return services;
    }
}
