using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

public sealed class MigrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task All_migrations_apply_to_a_new_database()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(postgres.ConnectionStringForNewDatabase());
        await using var context = await CreateContextAsync(services, cancellationToken);

        await context.Database.MigrateAsync(cancellationToken);

        (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Should().BeEmpty();
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Model_has_no_changes_without_a_migration()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(postgres.ConnectionString);
        await using var context = await CreateContextAsync(services, cancellationToken);

        context.Database.HasPendingModelChanges().Should().BeFalse(
            "every model change needs a migration: dotnet ef migrations add <Name> --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web");
    }

    private static ServiceProvider BuildServices(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{InfrastructureServiceCollectionExtensions.ConnectionStringName}"] = connectionString,
            })
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddInfrastructure(MigrationsAssembly.Instance)
            .BuildServiceProvider();
    }

    private static Task<AppDbContext> CreateContextAsync(ServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(cancellationToken);
}
