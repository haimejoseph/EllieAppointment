using System.Reflection;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public const string ConnectionStringName = "App";

    /// <summary>
    /// Registers <see cref="AppDbContext"/> through <see cref="IDbContextFactory{TContext}"/>, which interactive
    /// components need, and a health check that the database is reachable.
    /// Tables and columns use snake_case names so raw SQL needs no quoting.
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="migrationsAssembly">The assembly holding the EF Core migrations, passed in by the composition root.</param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, Assembly migrationsAssembly)
    {
        // The connection string is read when a context is first created, so configuration added late
        // (test overrides, for example) still applies.
        services.AddDbContextFactory<AppDbContext>((serviceProvider, options) => options
            .UseNpgsql(
                ReadConnectionString(serviceProvider.GetRequiredService<IConfiguration>()),
                npgsql => npgsql.MigrationsAssembly(migrationsAssembly))
            .UseSnakeCaseNamingConvention());

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

        return services;
    }

    private static string? ReadConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);

        // Design-time tools (adding a migration, for example) build the model without connecting.
        if (string.IsNullOrWhiteSpace(connectionString) && !EF.IsDesignTime)
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not set. Locally, run scripts/dev-setup.ps1. " +
                $"Elsewhere, set the ConnectionStrings__{ConnectionStringName} environment variable.");
        }

        return connectionString;
    }
}
