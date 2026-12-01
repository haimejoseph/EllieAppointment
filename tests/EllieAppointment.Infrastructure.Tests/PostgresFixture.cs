using EllieAppointment.Infrastructure.Tests;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace EllieAppointment.Infrastructure.Tests;

/// <summary>
/// One PostgreSQL server (in Docker) for the whole test assembly. Tests that change the database use
/// <see cref="ConnectionStringForNewDatabase"/> so they cannot affect each other.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>
    /// A connection string to a database that does not exist yet; EF Core migrations create it.
    /// </summary>
    public string ConnectionStringForNewDatabase() =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = $"test_{Guid.NewGuid():N}" }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
