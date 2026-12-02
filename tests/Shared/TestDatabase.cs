using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using Npgsql;

namespace EllieAppointment.Tests.Shared;

/// <summary>
/// A new, migrated database on a test PostgreSQL server, with the same three logins as a real environment:
/// the owner (migrations), the app role (one client, row-level security), and the system role (every client).
/// </summary>
public sealed record TestDatabase(string MigrationsConnectionString, string AppConnectionString, string SystemConnectionString)
{
    /// <param name="serverConnectionString">A superuser connection to the test server.</param>
    /// <param name="cancellationToken">Cancels the setup.</param>
    public static async Task<TestDatabase> CreateAsync(string serverConnectionString, CancellationToken cancellationToken)
    {
        var databaseName = $"test_{Guid.NewGuid():N}";
        var owner = new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = databaseName }.ConnectionString;

        await DatabaseMigrator.MigrateAsync(owner, MigrationsAssembly.Instance, cancellationToken);

        return new TestDatabase(
            owner,
            await EnableLoginAsync(owner, $"{databaseName}_app", cancellationToken),
            await EnableLoginAsync(owner, $"{databaseName}_system", cancellationToken));
    }

    public IReadOnlyDictionary<string, string?> Configuration => new Dictionary<string, string?>
    {
        ["ConnectionStrings:App"] = AppConnectionString,
        ["ConnectionStrings:System"] = SystemConnectionString,
        ["ConnectionStrings:Migrations"] = MigrationsConnectionString,

        // Tests create their own clients; parallel test hosts seeding the same demo clients would collide.
        ["DemoData:Seed"] = "false",

        // Background jobs would act on other tests' data; tests run the handlers directly.
        ["Jobs:Enabled"] = "false",

        // Uploaded files go to a temporary folder, not the source tree.
        ["Storage:Root"] = Path.Combine(Path.GetTempPath(), "ellieappointment-tests", "files"),
    };

    /// <summary>The migrations create the roles without a login; deployment (here, the test) gives them a password.</summary>
    private static async Task<string> EnableLoginAsync(string ownerConnectionString, string role, CancellationToken cancellationToken)
    {
        var password = Guid.NewGuid().ToString("N");

        await using (var connection = new NpgsqlConnection(ownerConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand($"ALTER ROLE \"{role}\" LOGIN PASSWORD '{password}'", connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(ownerConnectionString) { Username = role, Password = password }.ConnectionString;
    }
}
