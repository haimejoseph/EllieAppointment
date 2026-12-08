using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>
/// The background upkeep of every client's appointments through system access (a job has no current client). It
/// only changes statuses in bulk and finds clients; customer emails are sent by each client's own run.
/// </summary>
public sealed class AppointmentUpkeepStore(ISystemDbContextFactory contextFactory) : IAppointmentUpkeepStore
{
    public async Task<int> ExpireHoldsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Appointments
            .Where(appointment => appointment.Status == AppointmentStatus.Unverified && appointment.HoldExpiresUtc <= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(appointment => appointment.Status, AppointmentStatus.Expired)
                    .SetProperty(appointment => appointment.StatusChangedUtc, now),
                cancellationToken);
    }

    /// <summary>
    /// One conditional update, so an appointment staff mark as a no-show at the same moment keeps that mark: the row
    /// is changed only while it is still confirmed.
    /// </summary>
    public async Task<int> CompletePastAsync(DateTimeOffset endedBefore, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Appointments
            .Where(appointment => appointment.Status == AppointmentStatus.Confirmed && appointment.EndUtc <= endedBefore)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(appointment => appointment.Status, AppointmentStatus.Completed)
                    .SetProperty(appointment => appointment.StatusChangedUtc, now),
                cancellationToken);
    }

    public async Task<IReadOnlyList<ClientWithNotices>> ClientsWithNoticesDueAsync(DateTimeOffset now, TimeSpan reminderLead, DateTimeOffset expiredSince, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var latestStart = now + reminderLead;
        var withReminders = context.Appointments
            .Where(appointment => appointment.Status == AppointmentStatus.Confirmed
                && appointment.ReminderSentUtc == null
                && appointment.StartUtc > now
                && appointment.StartUtc <= latestStart)
            .Select(appointment => appointment.ClientId);
        var withNotices = context.Appointments
            .Where(appointment => (appointment.Status == AppointmentStatus.Unverified || appointment.Status == AppointmentStatus.Expired)
                && appointment.ExpiryNoticeSentUtc == null
                && appointment.HoldExpiresUtc <= now
                && appointment.HoldExpiresUtc > expiredSince)
            .Select(appointment => appointment.ClientId);
        var clientIds = withReminders.Union(withNotices);

        return await context.Clients
            .Where(client => client.Status != ClientStatus.Cancelled && clientIds.Contains(client.Id))
            .OrderBy(client => client.Id)
            .Select(client => new ClientWithNotices(client.Id, client.Status))
            .ToListAsync(cancellationToken);
    }
}
