using EllieAppointment.Application.Availability;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Availability;

/// <summary>
/// One client's data access, a new context per call like <see cref="Catalog.CatalogStore"/>. Loads the whole schedule
/// of the client (a few branches and staff), but only entries that have not ended: dated entries from yesterday on,
/// because a buffer early today can reach into yesterday's hours.
/// </summary>
internal sealed class ScheduleStore(IDbContextFactory<AppDbContext> dbContextFactory, TimeProvider timeProvider) : IScheduleStore
{
    public async Task<ClientSchedule?> LoadAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        return await LoadAsync(context, cancellationToken);
    }

    public async Task<Result> UpdateAsync(Func<ClientSchedule, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await LoadAsync(context, cancellationToken) is not { } schedule)
        {
            return Result.Failure("Your business could not be found. Sign in again.");
        }

        var result = change(schedule);
        if (!result.Succeeded)
        {
            return result;
        }

        context.AddRange(schedule.Added);
        context.RemoveRange(schedule.Removed);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return Result.Failure("Someone else changed this at the same time. Refresh the page and try again.");
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("Someone else changed this at the same time. Refresh the page and try again.");
        }
    }

    private async Task<ClientSchedule?> LoadAsync(AppDbContext context, CancellationToken cancellationToken)
    {
        if (context.ClientId is not { } clientId
            || await context.Clients.Select(client => client.TimeZone).SingleOrDefaultAsync(cancellationToken) is not { } timeZone)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var yesterday = LocalTimes.DateOf(LocalTimes.Zone(timeZone), now).AddDays(-1);

        return new ClientSchedule(
            clientId,
            timeZone,
            await context.Branches.ToListAsync(cancellationToken),
            await context.Staff.ToListAsync(cancellationToken),
            await context.BranchHours.ToListAsync(cancellationToken),
            await context.StaffHours.ToListAsync(cancellationToken),
            await context.SpecialHours.Where(hours => hours.Date >= yesterday).ToListAsync(cancellationToken),
            await context.BranchClosures.Where(closure => closure.LastDate >= yesterday).ToListAsync(cancellationToken),
            await context.BranchBlockedTimes.Where(blocked => blocked.EndUtc > now).ToListAsync(cancellationToken),
            await context.StaffTimeOff.Where(timeOff => timeOff.EndUtc > now).ToListAsync(cancellationToken));
    }
}
