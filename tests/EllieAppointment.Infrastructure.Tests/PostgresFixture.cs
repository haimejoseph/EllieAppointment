using DotNet.Testcontainers.Containers;
using EllieAppointment.Infrastructure.Tests;
using EllieAppointment.Tests.Shared;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace EllieAppointment.Infrastructure.Tests;

/// <summary>
/// One PostgreSQL server (in Docker) for the whole test assembly. Tests that change the schema use
/// <see cref="ConnectionStringForNewDatabase"/>; data tests share <see cref="GetSharedDatabaseAsync"/> and keep apart
/// by creating their own clients.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly SemaphoreSlim _sharedDatabaseLock = new(1, 1);
    private TestDatabase? _sharedDatabase;

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>
    /// A connection string to a database that does not exist yet; EF Core migrations create it.
    /// </summary>
    public string ConnectionStringForNewDatabase() =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = $"test_{Guid.NewGuid():N}" }.ConnectionString;

    /// <summary>A migrated database shared by the tests in this assembly.</summary>
    public async Task<TestDatabase> GetSharedDatabaseAsync(CancellationToken cancellationToken)
    {
        await _sharedDatabaseLock.WaitAsync(cancellationToken);
        try
        {
            return _sharedDatabase ??= await TestDatabase.CreateAsync(ConnectionString, cancellationToken);
        }
        finally
        {
            _sharedDatabaseLock.Release();
        }
    }

    /// <summary>Runs a command inside the server's container, where pg_dump and the other PostgreSQL tools are.</summary>
    public Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken) => _container.ExecAsync(command, cancellationToken);

    public Task CopyAsync(byte[] content, string path, CancellationToken cancellationToken) =>
        _container.CopyAsync(content, path, ct: cancellationToken);

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync()
    {
        _sharedDatabaseLock.Dispose();
        await _container.DisposeAsync();
    }
}
