using System.Globalization;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <param name="Range">The time asked for, in UTC; new times suggested to customers avoid it.</param>
/// <param name="Appointments">The appointments in it that keep their time, soonest first.</param>
public sealed record ScheduleConflicts(InstantRange Range, IReadOnlyList<AppointmentView> Appointments);

/// <summary>
/// Finds the appointments that blocked time, closed days, or time off would land on: confirmed ones, and holds still
/// waiting for their code, that have not ended and overlap the time (buffers not counted). Blocked time is refused
/// while there are any, so the business moves or cancels them first.
/// </summary>
/// <remarks>
/// The check runs just before the schedule is saved, not in the same transaction as appointment inserts: an
/// appointment made in that moment can still land in the new blocked time. The business sees it in the calendar.
/// </remarks>
public sealed class AppointmentConflicts(IAppointmentQueries queries, ICatalogStore catalogStore, TimeProvider timeProvider)
{
    private const int MaxListed = 5;
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    /// <returns>The conflicts, or null when the end is not after the start.</returns>
    public async Task<ScheduleConflicts?> ForTimeAsync(IReadOnlyCollection<Guid> branchIds, Guid? staffId, DateTime localStart, DateTime localEnd, CancellationToken cancellationToken)
    {
        if (await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return null;
        }

        var zone = LocalTimes.Zone(loaded.TimeZone);
        var (start, end) = (LocalTimes.ToUtc(zone, localStart), LocalTimes.ToUtc(zone, localEnd));
        return end > start ? await FindAsync(loaded, branchIds, staffId, new InstantRange(start, end), cancellationToken) : null;
    }

    /// <returns>The conflicts on whole days, or null when the last day is before the first.</returns>
    public async Task<ScheduleConflicts?> ForDatesAsync(IReadOnlyCollection<Guid> branchIds, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken)
    {
        if (lastDate < firstDate || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return null;
        }

        var zone = LocalTimes.Zone(loaded.TimeZone);
        var range = new InstantRange(LocalTimes.ToUtc(zone, firstDate, 0), LocalTimes.ToUtc(zone, lastDate.AddDays(1), 0));
        return await FindAsync(loaded, branchIds, null, range, cancellationToken);
    }

    /// <summary>"This blocked time overlaps 2 appointments: Tue 8 Dec 10:00, Haircut with Ana for Juan dela Cruz; .... Change or cancel them first."</summary>
    /// <param name="conflicts">The appointments found.</param>
    /// <param name="whatOverlaps">"This blocked time overlaps", "These closed days overlap", ...</param>
    public static string Refusal(ScheduleConflicts conflicts, string whatOverlaps)
    {
        var count = conflicts.Appointments.Count;
        var listed = conflicts.Appointments.Take(MaxListed)
            .Select(appointment => $"{appointment.LocalStart.ToString("ddd d MMM HH:mm", _culture)}, {appointment.ServiceName} with {appointment.StaffName} for {appointment.CustomerName}");
        var more = count > MaxListed ? $"; and {count - MaxListed} more" : "";
        return $"{whatOverlaps} {count} appointment{(count == 1 ? "" : "s")}: {string.Join("; ", listed)}{more}. Change or cancel {(count == 1 ? "it" : "them")} first.";
    }

    private async Task<ScheduleConflicts> FindAsync(LoadedCatalog loaded, IReadOnlyCollection<Guid> branchIds, Guid? staffId, InstantRange range, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var found = await queries.ListAsync(
            new AppointmentFilter(
                branchIds,
                StartFrom: range.Start.AddMinutes(-Domain.Catalog.Service.MaxDurationMinutes),
                StartTo: range.End,
                StaffId: staffId,
                Statuses: [AppointmentStatus.Confirmed, AppointmentStatus.Unverified]),
            cancellationToken);
        return new ScheduleConflicts(
            range,
            found.Where(appointment => appointment.HoldsTime(now) && appointment.EndUtc > now && appointment.StartUtc < range.End && appointment.EndUtc > range.Start)
                .Select(appointment => AdminAppointmentViews.View(appointment, loaded, now))
                .ToList());
    }
}
