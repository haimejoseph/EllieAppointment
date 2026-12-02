using EllieAppointment.Application.Clients;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

public sealed class MigrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task All_migrations_apply_to_a_new_database()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = postgres.ConnectionStringForNewDatabase();

        await DatabaseMigrator.MigrateAsync(connectionString, MigrationsAssembly.Instance, cancellationToken);

        await using var context = CreateContext(connectionString);
        (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Should().BeEmpty();
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Model_has_no_changes_without_a_migration()
    {
        await using var context = CreateContext(postgres.ConnectionString);

        context.Database.HasPendingModelChanges().Should().BeFalse(
            "every model change needs a migration: dotnet ef migrations add <Name> --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web");
    }

    private static AppDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(MigrationsAssembly.Instance))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AppDbContext(options, new NoClient());
    }

    private sealed class NoClient : IClientContext
    {
        public Guid? ClientId => null;
    }
}
