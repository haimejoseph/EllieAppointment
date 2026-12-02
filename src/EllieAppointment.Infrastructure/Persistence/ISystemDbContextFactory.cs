namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Creates <see cref="SystemDbContext"/>, which sees every client. Deliberately not an
/// <c>IDbContextFactory</c>, so it cannot be injected by accident where one client's data is meant.
/// </summary>
public interface ISystemDbContextFactory
{
    Task<SystemDbContext> CreateDbContextAsync(CancellationToken cancellationToken);
}
