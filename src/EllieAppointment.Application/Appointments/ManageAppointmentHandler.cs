using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Appointments;

/// <param name="Appointment">The appointment.</param>
/// <param name="CanChange">Whether the customer can still cancel or move it online.</param>
/// <param name="ChangeDeadline">Until when it can be changed online, on the client's clock.</param>
/// <param name="CutoffHours">The branch's cancellation cutoff.</param>
public sealed record ManagedAppointment(AppointmentSummary Appointment, bool CanChange, DateTime ChangeDeadline, int CutoffHours);

/// <summary>
/// What a customer can do through the private link in their confirmation email: cancel, or move to another free time
/// with the same staff member, until the branch's cancellation cutoff before the start. A move checks the time again
/// on the server with the customer rules (notice, days ahead, start times), keeps the booked length, and goes through
/// the double-booking guard. The customer and the branch's managers (the owner when it has none) are emailed.
/// The token is the only key; the current client comes from the site's address.
/// </summary>
public sealed class ManageAppointmentHandler(
    SlotFinder slotFinder,
    IAppointmentStore store,
    ICatalogStore catalogStore,
    IScheduleStore scheduleStore,
    IAlertRecipients alertRecipients,
    IEmailOutbox outbox,
    TimeProvider timeProvider)
{
    public const string LinkNotValid = "This link is no longer valid.";
    public const string TimeNotFree = "Sorry, that time is no longer free. Please choose another time.";
    public const string NotOnline = "This appointment cannot be changed online now. Please contact us.";

    /// <returns>The appointment behind the link, or null when the token is unknown, expired, or not this client's.</returns>
    public async Task<ManagedAppointment?> FindAsync(string? token, CancellationToken cancellationToken) =>
        await LoadAsync(token, cancellationToken) is { } found ? found.View : null;

    /// <summary>The free times of one month for the appointment's service and staff member, its own time included.</summary>
    public async Task<Result<MonthSlots>> FreeTimesAsync(string? token, DateOnly? month, CancellationToken cancellationToken)
    {
        if (await LoadAsync(token, cancellationToken) is not { } found)
        {
            return Result.Failure<MonthSlots>(LinkNotValid);
        }

        if (!found.View.CanChange)
        {
            return Result.Failure<MonthSlots>(NotOnline);
        }

        var appointment = found.Appointment;
        var times = await slotFinder.FindMonthAsync(appointment.BranchId, appointment.Services[0].ServiceId, appointment.StaffId, month, cancellationToken, Own(appointment));
        return times.Succeeded ? times : Result.Failure<MonthSlots>(NotOnline);
    }

    public async Task<Result> MoveAsync(string? token, DateTime localStart, CancellationToken cancellationToken)
    {
        if (await LoadAsync(token, cancellationToken) is not { } found)
        {
            return Result.Failure(LinkNotValid);
        }

        var appointment = found.Appointment;
        var start = LocalTimes.ToUtc(found.Zone, localStart);
        var chosen = await slotFinder.ChooseAsync(appointment.BranchId, appointment.Services[0].ServiceId, appointment.StaffId, start, cancellationToken, Own(appointment));
        if (!chosen.Succeeded)
        {
            return Result.Failure(NotOnline);
        }

        if (chosen.Value!.Slot is null)
        {
            return Result.Failure(TimeNotFree);
        }

        var now = timeProvider.GetUtcNow();
        var previousStart = found.View.Appointment.LocalStart;
        var moved = await store.ChangeTimeAsync(appointment.Id, appointment.StaffId, changing => changing.MoveByCustomer(start, found.View.CutoffHours, now), cancellationToken);
        if (!moved.Succeeded)
        {
            return moved;
        }

        if (await DescribeAsync(appointment.Id, cancellationToken) is { } summary)
        {
            await outbox.QueueAsync(AppointmentEmails.Moved(summary, previousStart, byCustomer: true), EmailKind.Changed, cancellationToken);
            foreach (var recipient in await alertRecipients.ForBranchAsync(appointment.BranchId, cancellationToken))
            {
                await outbox.QueueAsync(AppointmentEmails.MovedAlert(summary, previousStart, recipient), EmailKind.ChangeAlert, cancellationToken);
            }
        }

        return Result.Success;
    }

    public async Task<Result> CancelAsync(string? token, CancellationToken cancellationToken)
    {
        if (await LoadAsync(token, cancellationToken) is not { } found)
        {
            return Result.Failure(LinkNotValid);
        }

        var now = timeProvider.GetUtcNow();
        var cancelled = await store.UpdateAsync(found.Appointment.Id, changing => changing.CancelByCustomer(found.View.CutoffHours, now), cancellationToken);
        if (!cancelled.Succeeded)
        {
            return cancelled;
        }

        var summary = found.View.Appointment;
        await outbox.QueueAsync(AppointmentEmails.CancelledByCustomer(summary), EmailKind.Cancelled, cancellationToken);
        foreach (var recipient in await alertRecipients.ForBranchAsync(found.Appointment.BranchId, cancellationToken))
        {
            await outbox.QueueAsync(AppointmentEmails.CancellationAlert(summary, recipient), EmailKind.CancellationAlert, cancellationToken);
        }

        return Result.Success;
    }

    private static OwnBooking Own(Appointment appointment)
    {
        var line = appointment.Services[0];
        return new OwnBooking(appointment.Id, new ServiceTiming(line.DurationMinutes, line.BufferBeforeMinutes, line.BufferAfterMinutes));
    }

    private async Task<Found?> LoadAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100
            || await store.FindByManageTokenHashAsync(Secrets.Hash(token), cancellationToken) is not { } appointment
            || appointment.ManageTokenExpiresUtc <= timeProvider.GetUtcNow()
            || await catalogStore.LoadAsync(cancellationToken) is not { } loaded
            || await scheduleStore.LoadAsync(cancellationToken) is not { } schedule
            || AppointmentSummaries.Describe(appointment, loaded) is not { } summary)
        {
            return null;
        }

        var cutoff = schedule.FindBranch(appointment.BranchId)?.Rules.CancellationCutoffHours ?? AppointmentRules.Default.CancellationCutoffHours;
        var view = new ManagedAppointment(
            summary,
            appointment.CustomerCanChange(cutoff, timeProvider.GetUtcNow()),
            LocalTimes.ToLocal(schedule.Zone, appointment.CustomerChangeDeadline(cutoff)),
            cutoff);
        return new Found(appointment, view, schedule.Zone);
    }

    private async Task<AppointmentSummary?> DescribeAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        await store.FindAsync(appointmentId, cancellationToken) is { } appointment && await catalogStore.LoadAsync(cancellationToken) is { } loaded
            ? AppointmentSummaries.Describe(appointment, loaded)
            : null;

    private sealed record Found(Appointment Appointment, ManagedAppointment View, TimeZoneInfo Zone);
}
