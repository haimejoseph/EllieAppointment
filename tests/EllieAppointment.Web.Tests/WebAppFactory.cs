using EllieAppointment.Application.Email;
using EllieAppointment.Infrastructure;
using EllieAppointment.Tests.Shared;
using EllieAppointment.Web.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(WebAppFactory))]

namespace EllieAppointment.Web.Tests;

/// <summary>
/// The whole Web app in memory, using a migrated database on a PostgreSQL container shared by every test in this assembly.
/// </summary>
public sealed class WebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AppConnectionStringKey = $"ConnectionStrings:{InfrastructureServiceCollectionExtensions.AppConnectionStringName}";

    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private TestDatabase? _database;

    public TestDatabase Database => _database ?? throw new InvalidOperationException("The database is created in InitializeAsync.");

    /// <summary>Every email the app sent, instead of sending it. Queued emails are sent before the request returns.</summary>
    public FakeEmailSender Emails { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync();
        _database = await TestDatabase.CreateAsync(_server.GetConnectionString(), CancellationToken.None);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _server.DisposeAsync();
    }

    /// <summary>
    /// A copy of the app with extra configuration, added after (so overriding) the app's own sources.
    /// </summary>
    public WebApplicationFactory<Program> WithConfiguration(string key, string value) =>
        WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(configuration => configuration
            .AddInMemoryCollection(Database.Configuration)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Every test signs in from the same address; the limit itself has its own test.
                [RateLimits.SignInPostsPerMinuteKey] = "100000",
                [RateLimits.SiteFormPostsPerMinuteKey] = "100000",

                // The tests together send far more than a day's warning level; the warning has its own tests.
                [ApplicationServiceCollectionExtensions.DailyWarningKey] = "1000000",
            }));
        builder.ConfigureTestServices(services => services
            .AddSingleton<IEmailSender>(Emails)
            .AddSingleton<IOutboxSignal>(serviceProvider => new InlineOutboxSignal(serviceProvider.GetRequiredService<IServiceScopeFactory>())));
    }
}
