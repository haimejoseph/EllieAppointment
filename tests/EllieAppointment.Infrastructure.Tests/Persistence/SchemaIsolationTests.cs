using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

/// <summary>
/// Catches a new table that was created without <c>migrationBuilder.EnableClientIsolation(...)</c> or, for a table
/// without a client column, <c>migrationBuilder.EnableSystemOnlyAccess(...)</c>.
/// </summary>
public sealed class SchemaIsolationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Every_table_has_row_level_security_with_the_client_and_system_policies()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await postgres.GetSharedDatabaseAsync(cancellationToken);

        await using var connection = new NpgsqlConnection(database.MigrationsConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT table_class.relname
            FROM pg_class AS table_class
            WHERE table_class.relnamespace = 'public'::regnamespace
              AND table_class.relkind = 'r'
              AND table_class.relname <> '__EFMigrationsHistory'
              AND NOT (
                  table_class.relrowsecurity
                  AND EXISTS (SELECT FROM pg_policies AS policy WHERE policy.schemaname = 'public' AND policy.tablename = table_class.relname AND policy.policyname = 'system_access')
                  AND (
                      EXISTS (SELECT FROM pg_policies AS policy WHERE policy.schemaname = 'public' AND policy.tablename = table_class.relname AND policy.policyname = 'client_isolation')
                      OR NOT has_table_privilege(current_database() || '_app', table_class.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')))
            """,
            connection);

        var unprotected = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                unprotected.Add(reader.GetString(0));
            }
        }

        unprotected.Should().BeEmpty("every table needs migrationBuilder.EnableClientIsolation(...) or EnableSystemOnlyAccess(...) in the migration that creates it");
    }

    [Fact]
    public async Task The_shared_test_database_has_tables_to_check()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await postgres.GetSharedDatabaseAsync(cancellationToken);

        await using var connection = new NpgsqlConnection(database.MigrationsConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind = 'r' AND relrowsecurity", connection);

        ((long)(await command.ExecuteScalarAsync(cancellationToken))!).Should().BeGreaterThanOrEqualTo(3);
    }
}
