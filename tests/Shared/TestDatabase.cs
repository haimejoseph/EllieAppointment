using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using Npgsql;

namespace EllieAppointment.Tests.Shared;

/// <summary>
/// A new, migrated database on a test PostgreSQL server, with the connection strings the app uses.
/// </summary>
public sealed record TestDatabase(string MigrationsConnectionString, string AppConnectionString, string SystemConnectionString)
{
    /// <param name="serverConnectionString">A superuser connection to the test server.</param>
    /// <param name="cancellationToken">Cancels the setup.</param>
    public static async Task<TestDatabase> CreateAsync(string serverConnectionString, CancellationToken cancellationToken)
    {
        var owner = new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = $"test_{Guid.NewGuid():N}" }.ConnectionString;

        await DatabaseMigrator.MigrateAsync(owner, MigrationsAssembly.Instance, cancellationToken);

        return new TestDatabase(owner, owner, owner);
    }

    public IReadOnlyDictionary<string, string?> Configuration => new Dictionary<string, string?>
    {
        ["ConnectionStrings:App"] = AppConnectionString,
        ["ConnectionStrings:System"] = SystemConnectionString,
        ["ConnectionStrings:Migrations"] = MigrationsConnectionString,
    };
}
