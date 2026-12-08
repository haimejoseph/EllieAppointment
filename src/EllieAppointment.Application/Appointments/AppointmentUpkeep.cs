using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.Appointments;

/// <param name="ReminderHoursBefore">How long before the start the customer is reminded.</param>
public sealed record NoticeSettings(int ReminderHoursBefore = 24)
{
    public TimeSpan ReminderLead => TimeSpan.FromHours(Math.Clamp(ReminderHoursBefore, 1, 24 * 7));

    /// <summary>How late a "request not completed" notice may still go out, if the worker was down.</summary>
    public static readonly TimeSpan ExpiryNoticeWindow = TimeSpan.FromHours(6);
}

/// <param name="ClientId">The client.</param>
/// <param name="Status">Its status: suspended clients get reminders without a link, cancelled clients none.</param>
public sealed record ClientWithNotices(Guid ClientId, ClientStatus Status);

/// <summary>The background upkeep of every client's appointments, through system data access.</summary>
public interface IAppointmentUpkeepStore
{
    /// <summary>Marks unverified requests whose hold ran out <see cref="AppointmentStatus.Expired"/>.</summary>
    Task<int> ExpireHoldsAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Marks confirmed appointments that ended before <paramref name="endedBefore"/> completed.</summary>
    Task<int> CompletePastAsync(DateTimeOffset endedBefore, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Clients, other than cancelled ones, that may have reminders or "request not completed" notices to send. A
    /// rough cut: each client's own run applies the exact rules.
    /// </summary>
    Task<IReadOnlyList<ClientWithNotices>> ClientsWithNoticesDueAsync(DateTimeOffset now, TimeSpan reminderLead, DateTimeOffset expiredSince, CancellationToken cancellationToken);
}

/// <param name="ExpiredHolds">Requests marked expired.</param>
/// <param name="Completed">Appointments marked completed.</param>
public sealed record UpkeepResult(int ExpiredHolds, int Completed);

/// <summary>
/// The work across all clients: expiring stale holds (the store also does it before each new hold, for that staff
/// member), marking appointments completed a day after they end, and finding the clients with notices to send,
/// which then run <see cref="AppointmentNoticesHandler"/> as themselves.
/// </summary>
public sealed class AppointmentUpkeepHandler(IAppointmentUpkeepStore store, NoticeSettings settings, TimeProvider timeProvider)
{
    public async Task<UpkeepResult> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return new UpkeepResult(
            await store.ExpireHoldsAsync(now, cancellationToken),
            await store.CompletePastAsync(now - Appointment.CompletedAfterEnd, now, cancellationToken));
    }

    public Task<IReadOnlyList<ClientWithNotices>> ClientsWithNoticesDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return store.ClientsWithNoticesDueAsync(now, settings.ReminderLead, now - NoticeSettings.ExpiryNoticeWindow, cancellationToken);
    }
}
