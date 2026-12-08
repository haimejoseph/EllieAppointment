using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Availability;

/// <summary>
/// A staff member's own weekly hours and time off. The owner works with every branch's staff, a branch manager with
/// their own branches' staff; each change checks the person's current branch inside the same load as the change.
/// </summary>
public sealed class StaffScheduleHandler(
    IScheduleStore store,
    BranchAccess access,
    AppointmentConflicts conflicts,
    IClientContext clientContext,
    IAuditLog audit,
    TimeProvider timeProvider)
{
    private const string NoAccess = "That staff member no longer exists or is not at one of your branches. Refresh the page.";

    /// <returns>The schedule, or null when the person is not at a branch the admin may see.</returns>
    public async Task<StaffScheduleView?> GetAsync(Guid staffId, CancellationToken cancellationToken)
    {
        var branches = (await access.VisibleBranchesAsync(cancellationToken)).ToDictionary(branch => branch.Id, branch => branch.Name);
        if (await store.LoadAsync(cancellationToken) is not { } schedule
            || schedule.FindStaff(staffId) is not { } member
            || !branches.TryGetValue(member.BranchId, out var branchName))
        {
            return null;
        }

        return new StaffScheduleView(
            member.Id,
            member.Name,
            branchName,
            schedule.Zone.Id,
            schedule.Today(timeProvider.GetUtcNow()),
            schedule.OwnHoursOf(staffId)?.Ranges,
            schedule.OpeningHours(member.BranchId).Ranges,
            schedule.TimeOffOf(staffId).Select(timeOff => ScheduleWords.View(schedule.Zone, timeOff.Id, timeOff.Time, timeOff.Reason)).ToList());
    }

    /// <param name="staffId">The staff member.</param>
    /// <param name="ownHours">Their own weekly hours, or null for "whenever the branch is open".</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    public async Task<Result> SetHoursAsync(Guid staffId, IReadOnlyList<WeeklyRange>? ownHours, CancellationToken cancellationToken)
    {
        WeeklyHours? hours = null;
        if (ownHours is not null)
        {
            var created = WeeklyHours.Create(ownHours);
            if (created.Value is null)
            {
                return Result.Failure(created.Error!);
            }

            hours = created.Value;
        }

        return await ChangeAsync(
            staffId,
            (schedule, now) => schedule.SetStaffHours(staffId, hours, now),
            AuditActions.StaffHoursChanged,
            name => hours is null ? $"{name} now works whenever the branch is open." : $"Changed the working hours of {name}.",
            cancellationToken);
    }

    /// <returns>The staff member's appointments in the time off, or null when they are not at one of the admin's branches.</returns>
    public async Task<ScheduleConflicts?> TimeOffConflictsAsync(Guid staffId, TimeBlockInput input, CancellationToken cancellationToken) =>
        await store.LoadAsync(cancellationToken) is { } schedule
        && schedule.FindStaff(staffId) is { } member
        && (await AllowedBranchesAsync(cancellationToken)).Contains(member.BranchId)
            ? await conflicts.ForTimeAsync([member.BranchId], staffId, input.Start, input.End, cancellationToken)
            : null;

    /// <summary>Refused over the staff member's appointments (see <see cref="AppointmentConflicts"/>).</summary>
    public async Task<Result> AddTimeOffAsync(Guid staffId, TimeBlockInput input, CancellationToken cancellationToken)
    {
        if (await TimeOffConflictsAsync(staffId, input, cancellationToken) is { Appointments.Count: > 0 } found)
        {
            return Result.Failure(AppointmentConflicts.Refusal(found, "This time off overlaps"));
        }

        return await ChangeAsync(
            staffId,
            (schedule, now) => schedule.AddTimeOff(staffId, input.Start, input.End, input.Reason, now),
            AuditActions.TimeOffAdded,
            name => $"Added time off for {name} from {ScheduleWords.Time(input.Start)} to {ScheduleWords.Time(input.End)}.",
            cancellationToken);
    }

    public async Task<Result> RemoveTimeOffAsync(Guid timeOffId, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        var summary = "";
        Guid? staffId = null;
        var result = await store.UpdateAsync(schedule =>
        {
            if (schedule.FindTimeOff(timeOffId) is not { } timeOff || schedule.FindStaff(timeOff.StaffId) is not { } member || !allowed.Contains(member.BranchId))
            {
                return Result.Failure("That time off no longer exists or is not for staff at one of your branches. Refresh the page.");
            }

            staffId = member.Id;
            var view = ScheduleWords.View(schedule.Zone, timeOff.Id, timeOff.Time, timeOff.Reason);
            summary = $"Removed time off for {member.Name} from {ScheduleWords.Time(view.Start)} to {ScheduleWords.Time(view.End)}.";
            return schedule.RemoveTimeOff(timeOffId);
        }, cancellationToken);

        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, AuditActions.TimeOffRemoved, summary, staffId, cancellationToken);
        }

        return result;
    }

    private async Task<Result> ChangeAsync(
        Guid staffId,
        Func<ClientSchedule, DateTimeOffset, Result> change,
        string action,
        Func<string, string> summary,
        CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var name = "";
        var result = await store.UpdateAsync(schedule =>
        {
            if (schedule.FindStaff(staffId) is not { } member || !allowed.Contains(member.BranchId))
            {
                return Result.Failure(NoAccess);
            }

            name = member.Name;
            return change(schedule, now);
        }, cancellationToken);

        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, action, summary(name), staffId, cancellationToken);
        }

        return result;
    }

    private async Task<IReadOnlySet<Guid>> AllowedBranchesAsync(CancellationToken cancellationToken) =>
        (await access.VisibleBranchesAsync(cancellationToken)).Select(branch => branch.Id).ToHashSet();
}
