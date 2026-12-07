using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Catalog;

/// <summary>
/// One client's data access (query filters and row-level security for the current client). A new context per call,
/// because interactive screens live long. The catalog is small (tens of services and staff), so it is loaded whole,
/// with each staff member's number of upcoming appointments.
/// </summary>
internal sealed class CatalogStore(IDbContextFactory<AppDbContext> dbContextFactory, TimeProvider timeProvider) : ICatalogStore
{
    public async Task<LoadedCatalog?> LoadAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        return await LoadAsync(context, cancellationToken);
    }

    public async Task<Result> UpdateAsync(Func<ServiceCatalog, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await LoadAsync(context, cancellationToken) is not { } loaded)
        {
            return Result.Failure("Your business could not be found. Sign in again.");
        }

        var result = change(loaded.Catalog);
        if (!result.Succeeded)
        {
            return result;
        }

        context.AddRange(loaded.Catalog.Added);
        context.RemoveRange(loaded.Catalog.Removed);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation })
        {
            return Result.Failure("Someone else changed this at the same time. Refresh the page and try again.");
        }
    }

    public async Task<string?> FindPhotoKeyAsync(Guid staffId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Staff
            .Where(member => member.Id == staffId)
            .Select(member => member.PhotoKey)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<LoadedCatalog?> LoadAsync(AppDbContext context, CancellationToken cancellationToken)
    {
        if (context.ClientId is not { } clientId
            || await context.Clients.Select(client => new { client.StaffLimit, client.Currency, client.Name, client.TimeZone }).SingleOrDefaultAsync(cancellationToken) is not { } client)
        {
            return null;
        }

        var catalog = new ServiceCatalog(
            clientId,
            client.StaffLimit,
            await context.Branches.ToListAsync(cancellationToken),
            await context.Services.ToListAsync(cancellationToken),
            await context.BranchServices.ToListAsync(cancellationToken),
            await context.Staff.ToListAsync(cancellationToken),
            await context.StaffServices.ToListAsync(cancellationToken),
            await AppointmentQueries.UpcomingByStaffAsync(context, timeProvider.GetUtcNow(), cancellationToken));
        return new LoadedCatalog(catalog, client.Currency, client.Name, client.TimeZone);
    }
}
