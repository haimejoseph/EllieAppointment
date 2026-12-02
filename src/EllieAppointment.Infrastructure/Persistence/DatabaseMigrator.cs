using System.Reflection;
using EllieAppointment.Application.Clients;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Applies migrations with the role that owns the tables. The running app never migrates: its own role
/// cannot change the schema.
/// </summary>
public static class DatabaseMigrator
{
    public static async Task MigrateAsync(string ownerConnectionString, Assembly migrationsAssembly, CancellationToken cancellationToken)
    {
        var options = (DbContextOptions<AppDbContext>)InfrastructureServiceCollectionExtensions
            .UseDatabase(new DbContextOptionsBuilder<AppDbContext>(), ownerConnectionString, migrationsAssembly).Options;

        await using var context = new AppDbContext(options, NoClient.Instance);
        await context.Database.MigrateAsync(cancellationToken);
    }

    private sealed class NoClient : IClientContext
    {
        public static NoClient Instance { get; } = new();

        public Guid? ClientId => null;
    }
}
