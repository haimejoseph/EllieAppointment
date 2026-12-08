using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using EllieAppointment.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

/// <summary>
/// The app's real data access wiring (DI, scoped factory, connection strings) against a test database.
/// Each <see cref="ForClientAsync"/> call is its own DI scope, like a request or a circuit.
/// </summary>
internal sealed class DataAccess : IAsyncDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _services;
    private readonly List<AsyncServiceScope> _scopes = [];

    public DataAccess(TestDatabase database)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(database.Configuration)
            .AddInMemoryCollection(new Dictionary<string, string?> { [AccountLinks.AdminUrlKey] = "https://admin.example.com" })
            .Build();

        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development, ContentRootPath = AppContext.BaseDirectory })
            .AddScoped<TestClientContext>()
            .AddScoped<IClientContext>(services => services.GetRequiredService<TestClientContext>())
            .AddInfrastructure(MigrationsAssembly.Instance)
            .AddSingleton<IEmailOutbox>(Emails)
            .AddSingleton<ICurrentAdmin>(CurrentAdmin)
            .AddAdminIdentity().Services
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public static async Task<DataAccess> CreateAsync(PostgresFixture postgres, CancellationToken cancellationToken) =>
        new(await postgres.GetSharedDatabaseAsync(cancellationToken));

    /// <summary>Runs SQL on the context's own connection, opened by EF Core so the client is set on it.</summary>
    public static async Task<List<T>> QueryAsync<T>(AppDbContext context, string sql, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var values = new List<T>();
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add(reader.GetFieldValue<T>(0));
            }

            return values;
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    public Task<AppDbContext> ForClientAsync(Guid? clientId, CancellationToken cancellationToken)
    {
        var scope = _services.CreateAsyncScope();
        _scopes.Add(scope);
        scope.ServiceProvider.GetRequiredService<TestClientContext>().ClientId = clientId;
        return scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(cancellationToken);
    }

    /// <summary>Who the audit log records as acting; change <see cref="TestCurrentAdmin.Admin"/> per test.</summary>
    public TestCurrentAdmin CurrentAdmin { get; } = new();

    /// <summary>Every email queued through these services.</summary>
    public RecordingEmailOutbox Emails { get; } = new();

    /// <summary>A service from its own scope (like one request), so scoped services resolve too.</summary>
    public T Get<T>()
        where T : notnull
    {
        var scope = _services.CreateAsyncScope();
        _scopes.Add(scope);
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    /// <summary>A service from a new scope working for <paramref name="clientId"/>, like a signed-in admin's request.</summary>
    public T ForClient<T>(Guid? clientId)
        where T : notnull
    {
        var scope = _services.CreateAsyncScope();
        _scopes.Add(scope);
        scope.ServiceProvider.GetRequiredService<TestClientContext>().ClientId = clientId;
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    public ISystemDbContextFactory SystemFactory => _services.GetRequiredService<ISystemDbContextFactory>();

    public Task<SystemDbContext> SystemAsync(CancellationToken cancellationToken) => SystemFactory.CreateDbContextAsync(cancellationToken);

    /// <summary>A new client with one domain and one branch, saved through system access.</summary>
    public async Task<Client> CreateClientAsync(CancellationToken cancellationToken)
    {
        var slug = $"c{Guid.NewGuid():N}"[..20];
        var client = new Client($"Client {slug}", slug, Now);

        var domain = new ClientDomain($"{slug}.localhost", Now, isPrimary: true, isVerified: true);
        domain.AssignToClient(client.Id);
        var branch = new Branch("Main", "main", Now);
        branch.AssignToClient(client.Id);

        await using var context = await SystemAsync(cancellationToken);
        context.AddRange(client, domain, branch);
        await context.SaveChangesAsync(cancellationToken);
        return client;
    }

    /// <summary>A user saved directly through system access, without Identity's password or token handling.</summary>
    public async Task<AppUser> CreateUserAsync(AccountKind kind, Guid? clientId, CancellationToken cancellationToken)
    {
        var email = $"u{Guid.NewGuid():N}@example.com";
        var user = new AppUser(email, "Test User", kind, clientId, Now)
        {
            NormalizedEmail = email.ToUpperInvariant(),
            NormalizedUserName = email.ToUpperInvariant(),
        };

        await using var context = await SystemAsync(cancellationToken);
        context.Users.Add(user);
        await context.SaveChangesAsync(cancellationToken);
        return user;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var scope in _scopes)
        {
            await scope.DisposeAsync();
        }

        await _services.DisposeAsync();
    }

    internal sealed class TestCurrentAdmin : ICurrentAdmin
    {
        public CurrentAdminInfo? Admin { get; set; }

        public Task<CurrentAdminInfo?> GetAsync() => Task.FromResult(Admin);
    }

    private sealed class TestClientContext : IClientContext
    {
        public Guid? ClientId { get; set; }
    }
}
