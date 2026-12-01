using EllieAppointment.Infrastructure;
using EllieAppointment.Web.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(WebAppFactory))]

namespace EllieAppointment.Web.Tests;

/// <summary>
/// The whole Web app in memory, using a PostgreSQL container shared by every test in this assembly.
/// </summary>
public sealed class WebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ConnectionStringKey = $"ConnectionStrings:{InfrastructureServiceCollectionExtensions.ConnectionStringName}";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public async ValueTask InitializeAsync() => await _database.StartAsync();

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    /// <summary>
    /// A copy of the app with extra configuration, added after (so overriding) the app's own sources.
    /// </summary>
    public WebApplicationFactory<Program> WithConfiguration(string key, string value) =>
        WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })));

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ConnectionStringKey] = _database.GetConnectionString(),
            }));
}
