using System.Reflection;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.Email;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Posts;
using EllieAppointment.Application.Site;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Infrastructure.Appointments;
using EllieAppointment.Infrastructure.Branding;
using EllieAppointment.Infrastructure.Files;
using EllieAppointment.Infrastructure.Audit;
using EllieAppointment.Infrastructure.Availability;
using EllieAppointment.Infrastructure.Catalog;
using EllieAppointment.Infrastructure.Images;
using EllieAppointment.Infrastructure.ClientAdmin;
using EllieAppointment.Infrastructure.Email;
using EllieAppointment.Infrastructure.SuperAdmin;
using EllieAppointment.Infrastructure.Hosting;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Infrastructure.Posts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EllieAppointment.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>The app's own role: row-level security limits it to the current client.</summary>
    public const string AppConnectionStringName = "App";

    /// <summary>The system role: sees every client. Used only through <see cref="ISystemDbContextFactory"/>.</summary>
    public const string SystemConnectionStringName = "System";

    /// <summary>The role that owns the tables. Only design-time tools and migration runs use it, never the running app.</summary>
    public const string MigrationsConnectionStringName = "Migrations";

    /// <summary>
    /// Registers one client's data access (<see cref="IDbContextFactory{TContext}"/> of <see cref="AppDbContext"/>,
    /// which interactive components need), the system data access, the client hostname lookup, email sending, a database health check, and a startup check
    /// that the database roles cannot get around row-level security.
    /// The application must register a scoped <c>IClientContext</c>.
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="migrationsAssembly">The assembly holding the EF Core migrations, passed in by the composition root.</param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, Assembly migrationsAssembly)
    {
        // Scoped, not the default singleton: the factory builds contexts with the scope's IClientContext.
        // A singleton factory would resolve it from the root container and share one client across requests.
        // The connection string is read when a context is first created, so configuration added late
        // (test overrides, for example) still applies.
        services.AddDbContextFactory<AppDbContext>(
            (serviceProvider, options) => UseDatabase(
                    options,
                    ReadConnectionString(
                        serviceProvider.GetRequiredService<IConfiguration>(),
                        // Design-time tools (dotnet ef) migrate with the owner role; the running app never does.
                        EF.IsDesignTime ? MigrationsConnectionStringName : AppConnectionStringName),
                    migrationsAssembly)
                .AddInterceptors(ClientConnectionInterceptor.Instance),
            ServiceLifetime.Scoped);

        services.AddSingleton<SystemDbContextFactory>();
        services.AddSingleton<ISystemDbContextFactory>(serviceProvider => serviceProvider.GetRequiredService<SystemDbContextFactory>());
        services.AddHostedService<DatabaseRoleGuard>();
        services.AddSingleton<IClientHostLookup, ClientHostLookup>();
        services.AddSingleton<DemoDataSeeder>();
        services.AddSingleton<IClientAdministrationStore, ClientAdministrationStore>();
        services.AddSingleton<IClientErasureStore, ClientErasureStore>();
        services.AddSingleton<IClientDataExportStore, ClientDataExportStore>();
        services.AddSingleton<IPaymentStore, PaymentStore>();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<IOutboxStore, OutboxStore>();

        // Scoped: one client's data, through the scope's AppDbContext factory.
        services.AddScoped<IBranchStore, BranchStore>();
        services.AddScoped<ICatalogStore, CatalogStore>();
        services.AddScoped<IThemeStore, ThemeStore>();
        services.AddScoped<IPostStore, PostStore>();
        services.AddScoped<IScheduleStore, ScheduleStore>();
        services.AddScoped<IAppointmentStore, AppointmentStore>();
        services.AddScoped<IAppointmentQueries, AppointmentQueryStore>();
        services.AddScoped<ICustomerDataStore, CustomerDataStore>();
        services.AddScoped<IRetentionStore, RetentionStore>();
        services.AddScoped<IAppointmentUpkeepStore, AppointmentUpkeepStore>();
        services.AddScoped<IAlertRecipients, AlertRecipients>();
        services.AddScoped<IClientSiteLinks, ClientSiteLinks>();

        // Scoped: it asks the request's or circuit's ICurrentAdmin (registered by the web app) who is acting.
        services.AddScoped<IAuditLog, AuditLog>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddEmail();

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

        return services;
    }

    /// <summary>
    /// Shared database settings. Tables and columns use snake_case names so raw SQL needs no quoting.
    /// </summary>
    internal static DbContextOptionsBuilder UseDatabase(DbContextOptionsBuilder options, string? connectionString, Assembly? migrationsAssembly = null) =>
        options
            .UseNpgsql(connectionString, npgsql =>
            {
                if (migrationsAssembly is not null)
                {
                    npgsql.MigrationsAssembly(migrationsAssembly);
                }
            })
            .UseSnakeCaseNamingConvention();

    internal static string? ReadConnectionString(IConfiguration configuration, string name)
    {
        var connectionString = configuration.GetConnectionString(name);

        // Design-time tools (adding a migration, for example) build the model without connecting.
        if (string.IsNullOrWhiteSpace(connectionString) && !EF.IsDesignTime)
        {
            throw new InvalidOperationException(
                $"Connection string '{name}' is not set. Locally, run scripts/dev-setup.ps1. " +
                $"Elsewhere, set the ConnectionStrings__{name} environment variable.");
        }

        return connectionString;
    }
}
