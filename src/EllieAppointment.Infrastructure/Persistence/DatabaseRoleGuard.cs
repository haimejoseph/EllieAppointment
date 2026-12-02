using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Stops the app from starting when its database logins could get around row-level security: a superuser,
/// a role that may bypass it, a member of the role that owns the tables, or a role that may create objects.
/// A database that cannot be reached is logged and left to the health check, so a slow database does not
/// keep the app down.
/// </summary>
internal sealed class DatabaseRoleGuard(IConfiguration configuration, ILogger<DatabaseRoleGuard> logger) : IHostedService
{
    private static readonly string[] _checkedConnectionStrings =
    [
        InfrastructureServiceCollectionExtensions.AppConnectionStringName,
        InfrastructureServiceCollectionExtensions.SystemConnectionStringName,
    ];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var name in _checkedConnectionStrings)
        {
            var connectionString = InfrastructureServiceCollectionExtensions.ReadConnectionString(configuration, name)!;

            IReadOnlyList<string> problems;
            try
            {
                problems = await FindUnsafeRolePropertiesAsync(connectionString, cancellationToken);
            }
            catch (NpgsqlException exception)
            {
                logger.LogWarning(exception, "Could not check the database role of connection string {ConnectionStringName}", name);
                continue;
            }

            if (problems.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Connection string '{name}' uses a database role that can get around row-level security ({string.Join("; ", problems)}). " +
                    "Use the role created by the migrations (database name + _app or _system).");
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <returns>Why the role is unsafe, or nothing when it is safe.</returns>
    internal static async Task<IReadOnlyList<string>> FindUnsafeRolePropertiesAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
            SELECT
                role.rolsuper,
                role.rolbypassrls,
                EXISTS (
                    SELECT FROM pg_class AS class
                    WHERE class.relnamespace = 'public'::regnamespace AND pg_has_role(class.relowner, 'MEMBER')),
                has_schema_privilege('public', 'CREATE'),
                role.rolcreaterole OR role.rolcreatedb
            FROM pg_roles AS role
            WHERE role.rolname = current_user
            """,
            connection);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);

        var problems = new List<string>();
        AddIf(reader.GetBoolean(0), "is a superuser");
        AddIf(reader.GetBoolean(1), "may bypass row-level security");
        AddIf(reader.GetBoolean(2), "owns tables");
        AddIf(reader.GetBoolean(3), "may create objects in the public schema");
        AddIf(reader.GetBoolean(4), "may create roles or databases");
        return problems;

        void AddIf(bool condition, string problem)
        {
            if (condition)
            {
                problems.Add(problem);
            }
        }
    }
}
