using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

/// <summary>
/// The second isolation layer: PostgreSQL row-level security, seen through the app's own database role.
/// These tests skip the EF Core query filters on purpose, as a bug would, and the database still
/// separates the clients.
/// </summary>
public sealed class RowLevelSecurityTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Bypassing_the_query_filters_still_shows_only_the_current_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        await data.CreateClientAsync(_cancellationToken);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Clients.IgnoreQueryFilters().Select(client => client.Id).ToListAsync(_cancellationToken))
            .Should().Equal(clientA.Id);
        (await context.ClientDomains.IgnoreQueryFilters().Select(domain => domain.ClientId).ToListAsync(_cancellationToken))
            .Should().Equal(clientA.Id);
        (await context.Branches.IgnoreQueryFilters().Select(branch => branch.ClientId).ToListAsync(_cancellationToken))
            .Should().Equal(clientA.Id);
    }

    [Fact]
    public async Task Raw_SQL_sees_only_the_current_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        await data.CreateClientAsync(_cancellationToken);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await DataAccess.QueryAsync<Guid>(context, "SELECT id FROM clients", _cancellationToken)).Should().Equal(clientA.Id);
        (await DataAccess.QueryAsync<Guid>(context, "SELECT client_id FROM client_domains", _cancellationToken)).Should().Equal(clientA.Id);
        (await DataAccess.QueryAsync<Guid>(context, "SELECT client_id FROM branches", _cancellationToken)).Should().Equal(clientA.Id);
    }

    [Fact]
    public async Task Without_a_client_raw_SQL_sees_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await data.CreateClientAsync(_cancellationToken);

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await DataAccess.QueryAsync<long>(context, "SELECT count(*) FROM clients", _cancellationToken)).Should().Equal(0);
        (await DataAccess.QueryAsync<long>(context, "SELECT count(*) FROM client_domains", _cancellationToken)).Should().Equal(0);
        (await DataAccess.QueryAsync<long>(context, "SELECT count(*) FROM branches", _cancellationToken)).Should().Equal(0);
    }

    [Fact]
    public async Task Inserting_a_row_for_another_client_is_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var insert = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO branches (id, client_id, name, slug, is_active, created_utc) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, 'Stolen', 'stolen', true, {DataAccess.Now})",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task Inserting_without_a_client_is_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(null, _cancellationToken);

        var insert = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO branches (id, client_id, name, slug, is_active, created_utc) VALUES ({Guid.CreateVersion7()}, {client.Id}, 'North', 'north', true, {DataAccess.Now})",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task A_row_cannot_be_moved_to_another_client_in_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var update = () => context.Database.ExecuteSqlAsync($"UPDATE branches SET client_id = {clientB.Id}", _cancellationToken);

        (await update.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task Changing_or_deleting_another_clients_rows_affects_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Database.ExecuteSqlAsync($"UPDATE branches SET name = 'Hacked' WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM branches WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);

        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Branches.SingleAsync(branch => branch.ClientId == clientB.Id, _cancellationToken)).Name.Should().Be("Main");
    }

    [Fact]
    public async Task A_reused_pooled_connection_does_not_keep_the_previous_client()
    {
        var shared = await postgres.GetSharedDatabaseAsync(_cancellationToken);
        var onePooledConnection = new NpgsqlConnectionStringBuilder(shared.AppConnectionString) { MaxPoolSize = 1 }.ConnectionString;
        await using var data = new DataAccess(shared with { AppConnectionString = onePooledConnection });
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);

        int firstBackend;
        await using (var contextA = await data.ForClientAsync(clientA.Id, _cancellationToken))
        {
            firstBackend = (await DataAccess.QueryAsync<int>(contextA, "SELECT pg_backend_pid()", _cancellationToken)).Single();
        }

        await using var contextB = await data.ForClientAsync(clientB.Id, _cancellationToken);
        (await DataAccess.QueryAsync<int>(contextB, "SELECT pg_backend_pid()", _cancellationToken)).Single().Should().Be(firstBackend, "the pool has one connection");
        (await DataAccess.QueryAsync<Guid>(contextB, "SELECT client_id FROM branches", _cancellationToken)).Should().Equal(clientB.Id);

        await using var contextWithoutClient = await data.ForClientAsync(null, _cancellationToken);
        (await DataAccess.QueryAsync<string>(contextWithoutClient, "SELECT current_setting('app.client_id', true)", _cancellationToken)).Single().Should().BeEmpty();
        (await DataAccess.QueryAsync<long>(contextWithoutClient, "SELECT count(*) FROM branches", _cancellationToken)).Should().Equal(0);
    }

    [Fact]
    public async Task A_connection_opened_outside_EF_Core_sees_no_client_data()
    {
        var shared = await postgres.GetSharedDatabaseAsync(_cancellationToken);
        await using var data = new DataAccess(shared);
        await data.CreateClientAsync(_cancellationToken);

        await using var connection = new NpgsqlConnection(shared.AppConnectionString);
        await connection.OpenAsync(_cancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM branches", connection);

        (await command.ExecuteScalarAsync(_cancellationToken)).Should().Be(0L);
    }

    [Theory]
    [InlineData("UPDATE clients SET name = 'Renamed'")]
    [InlineData("UPDATE client_domains SET is_verified = true")]
    [InlineData("SELECT count(*) FROM \"__EFMigrationsHistory\"")]
    [InlineData("CREATE TABLE sneaky (id int)")]
    public async Task The_app_role_cannot_change_clients_hostnames_or_the_schema(string sql)
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);

        var execute = () => context.Database.ExecuteSqlRawAsync(sql, _cancellationToken);

        (await execute.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task The_system_role_sees_every_client()
    {
        var shared = await postgres.GetSharedDatabaseAsync(_cancellationToken);
        await using var data = new DataAccess(shared);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);

        await using var connection = new NpgsqlConnection(shared.SystemConnectionString);
        await connection.OpenAsync(_cancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(DISTINCT client_id) FROM branches WHERE client_id = ANY(@ids)", connection);
        command.Parameters.AddWithValue("ids", new[] { clientA.Id, clientB.Id });

        (await command.ExecuteScalarAsync(_cancellationToken)).Should().Be(2L);
    }

    [Fact]
    public async Task The_app_and_system_roles_pass_the_startup_role_check()
    {
        var shared = await postgres.GetSharedDatabaseAsync(_cancellationToken);

        (await DatabaseRoleGuard.FindUnsafeRolePropertiesAsync(shared.AppConnectionString, _cancellationToken)).Should().BeEmpty();
        (await DatabaseRoleGuard.FindUnsafeRolePropertiesAsync(shared.SystemConnectionString, _cancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_owner_role_fails_the_startup_role_check()
    {
        var shared = await postgres.GetSharedDatabaseAsync(_cancellationToken);

        var problems = await DatabaseRoleGuard.FindUnsafeRolePropertiesAsync(shared.MigrationsConnectionString, _cancellationToken);

        problems.Should().Contain(["is a superuser", "owns tables"]);
    }
}
