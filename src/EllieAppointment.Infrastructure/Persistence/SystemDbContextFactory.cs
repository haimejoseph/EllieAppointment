using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace EllieAppointment.Infrastructure.Persistence;

internal sealed class SystemDbContextFactory(IConfiguration configuration) : ISystemDbContextFactory
{
    private readonly Lazy<DbContextOptions<SystemDbContext>> _options = new(() =>
        (DbContextOptions<SystemDbContext>)InfrastructureServiceCollectionExtensions.UseDatabase(
            new DbContextOptionsBuilder<SystemDbContext>(),
            InfrastructureServiceCollectionExtensions.ReadConnectionString(
                configuration, InfrastructureServiceCollectionExtensions.SystemConnectionStringName)).Options);

    public Task<SystemDbContext> CreateDbContextAsync(CancellationToken cancellationToken) =>
        Task.FromResult(CreateDbContext());

    public SystemDbContext CreateDbContext() => new(_options.Value);
}
