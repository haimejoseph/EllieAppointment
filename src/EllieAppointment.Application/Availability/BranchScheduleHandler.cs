using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Availability;

/// <summary>
/// A branch's opening hours, special hours, closed days, blocked time, and appointment rules. The owner works with
/// every branch, a branch manager with their own; each change checks the branch inside the same load as the change.
/// Blocked time and closed days are refused over appointments (see <see cref="AppointmentConflicts"/>).
/// </summary>
public sealed class BranchScheduleHandler(
    IScheduleStore store,
    BranchAccess access,
    SlotFinder slots,
    AppointmentConflicts conflicts,
    IClientContext clientContext,
    IAuditLog audit,
    TimeProvider timeProvider)
{
    private const string NoAccess = "That branch no longer exists or is not one of yours. Refresh the page.";

    /// <summary>The branches the signed-in admin may work with.</summary>
    public Task<IReadOnlyList<BranchDetails>> BranchesAsync(CancellationToken cancellationToken) => access.VisibleBranchesAsync(cancellationToken);

    /// <returns>The schedule, or null when the branch is not one the admin may see.</returns>
    public async Task<BranchScheduleView?> GetAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if ((await access.VisibleBranchesAsync(cancellationToken)).SingleOrDefault(branch => branch.Id == branchId) is not { } details
            || await store.LoadAsync(cancellationToken) is not { } schedule
            || schedule.FindBranch(branchId) is not { } branch)
        {
            return null;
        }

        var today = schedule.Today(timeProvider.GetUtcNow());
        return new BranchScheduleView(
            details,
            schedule.Zone.Id,
            today,
            schedule.OpeningHours(branchId).Ranges,
            branch.Rules,
            schedule.ClosuresOf(branchId)
                .Where(closure => closure.LastDate >= today)
                .Select(closure => new ClosureView(closure.Id, closure.FirstDate, closure.LastDate, closure.Reason))
                .ToList(),
            schedule.SpecialHoursOf(branchId)
                .Where(date => date.Key >= today)
                .Select(date => new SpecialHoursView(date.Key, date.Value))
                .ToList(),
            schedule.BlockedTimesOf(branchId).Select(blocked => ScheduleWords.View(schedule.Zone, blocked.Id, blocked.Time, blocked.Reason)).ToList());
    }

    public async Task<Result> SetOpeningHoursAsync(Guid branchId, IReadOnlyList<WeeklyRange> ranges, CancellationToken cancellationToken)
    {
        var hours = WeeklyHours.Create(ranges);
        return hours.Value is null
            ? Result.Failure(hours.Error!)
            : await ChangeAsync(branchId, (schedule, now) => schedule.SetOpeningHours(branchId, hours.Value, now), AuditActions.OpeningHoursChanged, name => $"Changed the opening hours of {name}.", cancellationToken);
    }

    public Task<Result> SetRulesAsync(Guid branchId, AppointmentRules rules, CancellationToken cancellationToken) =>
        ChangeAsync(branchId, (schedule, _) => schedule.SetRules(branchId, rules), AuditActions.AppointmentRulesChanged, name => $"Changed the appointment rules of {name}.", cancellationToken);

    /// <summary>Replaces the hours on one date; no ranges puts the date back on the weekly hours.</summary>
    public Task<Result> SetSpecialHoursAsync(Guid branchId, DateOnly date, IReadOnlyList<TimeOfDayRange> hours, CancellationToken cancellationToken) =>
        ChangeAsync(
            branchId,
            (schedule, now) => schedule.SetSpecialHours(branchId, date, hours, now),
            AuditActions.SpecialHoursChanged,
            name => hours.Count == 0
                ? $"Removed the special hours of {name} on {ScheduleWords.Date(date)}."
                : $"Set special hours for {name} on {ScheduleWords.Date(date)}: {string.Join(", ", hours)}.",
            cancellationToken);

    /// <returns>The appointments the blocked time would land on, or null when the branch is not one of the admin's.</returns>
    public async Task<ScheduleConflicts?> BlockedTimeConflictsAsync(Guid branchId, TimeBlockInput input, CancellationToken cancellationToken) =>
        (await AllowedBranchesAsync(cancellationToken)).Contains(branchId)
            ? await conflicts.ForTimeAsync([branchId], null, input.Start, input.End, cancellationToken)
            : null;

    public async Task<Result> BlockTimeAsync(Guid branchId, TimeBlockInput input, CancellationToken cancellationToken)
    {
        if (await BlockedTimeConflictsAsync(branchId, input, cancellationToken) is { Appointments.Count: > 0 } found)
        {
            return Result.Failure(AppointmentConflicts.Refusal(found, "This blocked time overlaps"));
        }

        return await ChangeAsync(
            branchId,
            (schedule, now) => schedule.BlockTime(branchId, input.Start, input.End, input.Reason, now),
            AuditActions.TimeBlocked,
            name => $"Blocked time at {name} from {ScheduleWords.Time(input.Start)} to {ScheduleWords.Time(input.End)}.",
            cancellationToken);
    }

    /// <returns>The appointments on the closed days, or null when a branch is not one of the admin's.</returns>
    public async Task<ScheduleConflicts?> ClosureConflictsAsync(ClosureInput input, CancellationToken cancellationToken) =>
        input.BranchIds.All((await AllowedBranchesAsync(cancellationToken)).Contains)
            ? await conflicts.ForDatesAsync(input.BranchIds, input.FirstDate, input.LastDate, cancellationToken)
            : null;

    /// <summary>Closes one or more branches for whole days. Every branch must be one the admin may work with.</summary>
    public async Task<Result> AddClosureAsync(ClosureInput input, CancellationToken cancellationToken)
    {
        if (input.LastDate < input.FirstDate)
        {
            return Result.Failure("The last day cannot be before the first.");
        }

        var allowed = await AllowedBranchesAsync(cancellationToken);
        if (!input.BranchIds.All(allowed.Contains))
        {
            return Result.Failure("You can only close your own branches.");
        }

        if (await conflicts.ForDatesAsync(input.BranchIds, input.FirstDate, input.LastDate, cancellationToken) is { Appointments.Count: > 0 } found)
        {
            return Result.Failure(AppointmentConflicts.Refusal(found, input.FirstDate == input.LastDate ? "This closed day overlaps" : "These closed days overlap"));
        }

        var now = timeProvider.GetUtcNow();
        var names = "";
        var result = await store.UpdateAsync(schedule =>
        {
            names = string.Join(", ", input.BranchIds.Select(branchId => schedule.FindBranch(branchId)?.Name));
            return schedule.CloseBranches(input.BranchIds, new DateRange(input.FirstDate, input.LastDate), input.Reason, now);
        }, cancellationToken);

        var target = input.BranchIds.Count == 1 ? input.BranchIds.Single() : (Guid?)null;
        return await AuditedAsync(result, AuditActions.ClosureAdded, $"Closed {names} {ScheduleWords.Dates(input.FirstDate, input.LastDate)}.", target, cancellationToken);
    }

    public async Task<Result> RemoveClosureAsync(Guid closureId, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        var summary = "";
        Guid? branchId = null;
        var result = await store.UpdateAsync(schedule =>
        {
            if (schedule.FindClosure(closureId) is not { } closure || !allowed.Contains(closure.BranchId))
            {
                return Result.Failure("That closed day no longer exists or is not at one of your branches. Refresh the page.");
            }

            branchId = closure.BranchId;
            summary = $"Reopened {schedule.FindBranch(closure.BranchId)?.Name} {ScheduleWords.Dates(closure.FirstDate, closure.LastDate)}.";
            return schedule.RemoveClosure(closureId);
        }, cancellationToken);

        return await AuditedAsync(result, AuditActions.ClosureRemoved, summary, branchId, cancellationToken);
    }

    public async Task<Result> RemoveBlockedTimeAsync(Guid blockedTimeId, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        var summary = "";
        Guid? branchId = null;
        var result = await store.UpdateAsync(schedule =>
        {
            if (schedule.FindBlockedTime(blockedTimeId) is not { } blocked || !allowed.Contains(blocked.BranchId))
            {
                return Result.Failure("That blocked time no longer exists or is not at one of your branches. Refresh the page.");
            }

            branchId = blocked.BranchId;
            var view = ScheduleWords.View(schedule.Zone, blocked.Id, blocked.Time, blocked.Reason);
            summary = $"Removed blocked time at {schedule.FindBranch(blocked.BranchId)?.Name} from {ScheduleWords.Time(view.Start)} to {ScheduleWords.Time(view.End)}.";
            return schedule.RemoveBlockedTime(blockedTimeId);
        }, cancellationToken);

        return await AuditedAsync(result, AuditActions.BlockedTimeRemoved, summary, branchId, cancellationToken);
    }

    /// <summary>The services and staff to choose from in the preview.</summary>
    public async Task<IReadOnlyList<OfferedService>> PreviewChoicesAsync(Guid branchId, CancellationToken cancellationToken) =>
        (await AllowedBranchesAsync(cancellationToken)).Contains(branchId) ? await slots.OfferedAtAsync(branchId, cancellationToken) : [];

    /// <summary>The free start times as customers will see them, so the admin can check the settings.</summary>
    public async Task<Result<IReadOnlyList<AvailableSlot>>> PreviewSlotsAsync(SlotQuery query, CancellationToken cancellationToken) =>
        (await AllowedBranchesAsync(cancellationToken)).Contains(query.BranchId)
            ? await slots.FindAsync(query, cancellationToken)
            : Result.Failure<IReadOnlyList<AvailableSlot>>(NoAccess);

    private async Task<Result> ChangeAsync(
        Guid branchId,
        Func<ClientSchedule, DateTimeOffset, Result> change,
        string action,
        Func<string?, string> summary,
        CancellationToken cancellationToken)
    {
        if (!(await AllowedBranchesAsync(cancellationToken)).Contains(branchId))
        {
            return Result.Failure(NoAccess);
        }

        var now = timeProvider.GetUtcNow();
        string? name = null;
        var result = await store.UpdateAsync(schedule =>
        {
            name = schedule.FindBranch(branchId)?.Name;
            return change(schedule, now);
        }, cancellationToken);

        return await AuditedAsync(result, action, summary(name), branchId, cancellationToken);
    }

    private async Task<IReadOnlySet<Guid>> AllowedBranchesAsync(CancellationToken cancellationToken) =>
        (await access.VisibleBranchesAsync(cancellationToken)).Select(branch => branch.Id).ToHashSet();

    private async Task<Result> AuditedAsync(Result result, string action, string summary, Guid? targetId, CancellationToken cancellationToken)
    {
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, action, summary, targetId, cancellationToken);
        }

        return result;
    }
}
