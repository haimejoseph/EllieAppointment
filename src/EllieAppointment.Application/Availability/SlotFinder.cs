using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Availability;

/// <param name="BranchId">Where.</param>
/// <param name="ServiceId">What.</param>
/// <param name="StaffId">Who, or null for "Any available".</param>
/// <param name="From">The first date wanted, in the client's time zone.</param>
/// <param name="To">The last date wanted.</param>
public sealed record SlotQuery(Guid BranchId, Guid ServiceId, Guid? StaffId, DateOnly From, DateOnly To);

/// <summary>
/// The free start times of the current client for a service at a branch, never trusting what was asked: the service
/// must be bookable there, a chosen staff member must perform it there, and "Any available" considers only the
/// qualified active staff of that branch. Used by the admin preview now and the public appointment pages later.
/// Existing appointments are not counted yet: Phase 5 adds them as each staff member's busy time.
/// </summary>
public sealed class SlotFinder(ICatalogStore catalogStore, IScheduleStore scheduleStore, TimeProvider timeProvider)
{
    /// <summary>The most dates one search covers, so a request cannot make the server work through a whole year.</summary>
    public const int MaxDays = 62;

    public async Task<Result<IReadOnlyList<AvailableSlot>>> FindAsync(SlotQuery query, CancellationToken cancellationToken)
    {
        if (query.To < query.From)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>("The last date cannot be before the first.");
        }

        if (query.To.DayNumber - query.From.DayNumber + 1 > MaxDays)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>($"Search at most {MaxDays} days at a time.");
        }

        if (await catalogStore.LoadAsync(cancellationToken) is not { } loaded || await scheduleStore.LoadAsync(cancellationToken) is not { } schedule)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>("This business could not be found.");
        }

        var catalog = loaded.Catalog;
        var qualified = catalog.QualifiedStaff(query.BranchId, query.ServiceId);
        if (qualified.Count == 0 || catalog.FindService(query.ServiceId) is not { } service || schedule.FindBranch(query.BranchId) is not { } branch)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>("That service is not offered at this branch.");
        }

        var staff = query.StaffId is { } staffId ? qualified.Where(member => member.Id == staffId).ToList() : qualified;
        if (staff.Count == 0)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>("That staff member does not perform this service at this branch.");
        }

        var search = new SlotSearch(
            schedule.Zone,
            timeProvider.GetUtcNow(),
            branch.Rules,
            ServiceTiming.Of(service),
            schedule.CalendarOf(branch.Id),
            staff.Select(member => schedule.CalendarOfStaff(member.Id, busy: [])).ToList(),
            query.From,
            query.To);
        return Result.Of(SlotCalculator.Find(search));
    }
}
