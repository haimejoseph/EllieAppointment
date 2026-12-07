using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Availability;

/// <summary>
/// One client's working times, changed together so the rules hold: everything points at the client's own branches
/// and staff; weekly and special hours never overlap within a day; staff with their own hours have at least one range;
/// and nothing new starts on a past date.
/// <para>
/// It holds only what has not ended yet (special hours and closures from today in the client's time zone, blocked time
/// and time off that end after now). Past entries are history and are never changed.
/// Blocked time or time off over existing appointments is checked by the caller (from Phase 6 on).
/// </para>
/// </summary>
public sealed class ClientSchedule
{
    /// <summary>Longest closure, blocked time, or time off in one entry.</summary>
    public const int MaxDays = 366;

    private readonly List<Branch> _branches;
    private readonly List<Staff> _staff;
    private readonly List<BranchHours> _branchHours;
    private readonly List<StaffHours> _staffHours;
    private readonly List<SpecialHours> _specialHours;
    private readonly List<BranchClosure> _closures;
    private readonly List<BranchBlockedTime> _blockedTimes;
    private readonly List<StaffTimeOff> _timeOff;
    private readonly List<ClientOwnedEntity> _added = [];
    private readonly List<ClientOwnedEntity> _removed = [];

    public ClientSchedule(
        Guid clientId,
        string timeZone,
        IEnumerable<Branch> branches,
        IEnumerable<Staff> staff,
        IEnumerable<BranchHours> branchHours,
        IEnumerable<StaffHours> staffHours,
        IEnumerable<SpecialHours> specialHours,
        IEnumerable<BranchClosure> closures,
        IEnumerable<BranchBlockedTime> blockedTimes,
        IEnumerable<StaffTimeOff> timeOff)
    {
        ClientId = clientId;
        Zone = LocalTimes.Zone(timeZone);
        _branches = branches.ToList();
        _staff = staff.ToList();
        _branchHours = branchHours.ToList();
        _staffHours = staffHours.ToList();
        _specialHours = specialHours.ToList();
        _closures = closures.ToList();
        _blockedTimes = blockedTimes.ToList();
        _timeOff = timeOff.ToList();

        IEnumerable<ClientOwnedEntity> all =
            [.. _branches, .. _staff, .. _branchHours, .. _staffHours, .. _specialHours, .. _closures, .. _blockedTimes, .. _timeOff];
        if (all.Any(entity => entity.ClientId != clientId))
        {
            throw new ArgumentException("Everything in the schedule must belong to the client.", nameof(clientId));
        }
    }

    public Guid ClientId { get; }

    /// <summary>The client's time zone: hours and dates are read in it.</summary>
    public TimeZoneInfo Zone { get; }

    public IReadOnlyList<Branch> Branches => _branches;

    public IReadOnlyList<Staff> StaffMembers => _staff;

    /// <summary>New rows, to be saved.</summary>
    public IReadOnlyList<ClientOwnedEntity> Added => _added;

    /// <summary>Rows to delete.</summary>
    public IReadOnlyList<ClientOwnedEntity> Removed => _removed;

    public Branch? FindBranch(Guid branchId) => _branches.SingleOrDefault(branch => branch.Id == branchId);

    public Staff? FindStaff(Guid staffId) => _staff.SingleOrDefault(member => member.Id == staffId);

    public BranchClosure? FindClosure(Guid closureId) => _closures.SingleOrDefault(closure => closure.Id == closureId);

    public BranchBlockedTime? FindBlockedTime(Guid blockedTimeId) => _blockedTimes.SingleOrDefault(blocked => blocked.Id == blockedTimeId);

    public StaffTimeOff? FindTimeOff(Guid timeOffId) => _timeOff.SingleOrDefault(timeOff => timeOff.Id == timeOffId);

    public DateOnly Today(DateTimeOffset now) => LocalTimes.DateOf(Zone, now);

    public WeeklyHours OpeningHours(Guid branchId) =>
        WeeklyHours.From(_branchHours.Where(hours => hours.BranchId == branchId).Select(hours => hours.Range));

    /// <returns>Their own hours, or null when they work whenever the branch is open.</returns>
    public WeeklyHours? OwnHoursOf(Guid staffId) =>
        FindStaff(staffId) is { HasOwnHours: true }
            ? WeeklyHours.From(_staffHours.Where(hours => hours.StaffId == staffId).Select(hours => hours.Range))
            : null;

    public IReadOnlyList<BranchClosure> ClosuresOf(Guid branchId) =>
        _closures.Where(closure => closure.BranchId == branchId).OrderBy(closure => closure.FirstDate).ToList();

    public IReadOnlyDictionary<DateOnly, IReadOnlyList<TimeOfDayRange>> SpecialHoursOf(Guid branchId) =>
        _specialHours
            .Where(hours => hours.BranchId == branchId)
            .GroupBy(hours => hours.Date)
            .OrderBy(date => date.Key)
            .ToDictionary(date => date.Key, date => (IReadOnlyList<TimeOfDayRange>)date.Select(hours => hours.Time).OrderBy(time => time.StartMinute).ToList());

    public IReadOnlyList<BranchBlockedTime> BlockedTimesOf(Guid branchId) =>
        _blockedTimes.Where(blocked => blocked.BranchId == branchId).OrderBy(blocked => blocked.StartUtc).ToList();

    public IReadOnlyList<StaffTimeOff> TimeOffOf(Guid staffId) =>
        _timeOff.Where(timeOff => timeOff.StaffId == staffId).OrderBy(timeOff => timeOff.StartUtc).ToList();

    /// <summary>The branch's hours for the slot engine.</summary>
    public BranchCalendar CalendarOf(Guid branchId) =>
        new(
            OpeningHours(branchId),
            SpecialHoursOf(branchId),
            ClosuresOf(branchId).Select(closure => closure.Dates).ToList(),
            BlockedTimesOf(branchId).Select(blocked => blocked.Time).ToList());

    /// <summary>The staff member's hours for the slot engine.</summary>
    /// <param name="staffId">The staff member.</param>
    /// <param name="busy">Their existing appointments, each including its buffers.</param>
    public StaffCalendar CalendarOfStaff(Guid staffId, IReadOnlyList<InstantRange> busy) =>
        new(staffId, OwnHoursOf(staffId), TimeOffOf(staffId).Select(timeOff => timeOff.Time).ToList(), busy);

    public Result SetOpeningHours(Guid branchId, WeeklyHours hours, DateTimeOffset now)
    {
        if (FindBranch(branchId) is null)
        {
            return Result.Failure(BranchNotFound);
        }

        foreach (var row in _branchHours.Where(row => row.BranchId == branchId).ToList())
        {
            Remove(_branchHours, row);
        }

        foreach (var range in hours.Ranges)
        {
            Add(_branchHours, new BranchHours(branchId, range, now));
        }

        return Result.Success;
    }

    public Result SetRules(Guid branchId, AppointmentRules rules)
    {
        if (FindBranch(branchId) is not { } branch)
        {
            return Result.Failure(BranchNotFound);
        }

        if (rules.Problem() is { } problem)
        {
            return Result.Failure(problem);
        }

        branch.SetRules(rules);
        return Result.Success;
    }

    /// <param name="staffId">The staff member.</param>
    /// <param name="ownHours">Their own weekly hours, or null for "whenever the branch is open".</param>
    /// <param name="now">The current instant.</param>
    public Result SetStaffHours(Guid staffId, WeeklyHours? ownHours, DateTimeOffset now)
    {
        if (FindStaff(staffId) is not { } member)
        {
            return Result.Failure(StaffNotFound);
        }

        if (ownHours is { IsEmpty: true })
        {
            return Result.Failure($"Give {member.Name} at least one time range, or let them work whenever the branch is open. Use time off for days away.");
        }

        foreach (var row in _staffHours.Where(row => row.StaffId == staffId).ToList())
        {
            Remove(_staffHours, row);
        }

        foreach (var range in ownHours?.Ranges ?? [])
        {
            Add(_staffHours, new StaffHours(staffId, range, now));
        }

        member.UseOwnHours(ownHours is not null);
        return Result.Success;
    }

    /// <summary>Closes one or more branches for whole days; the owner may close every branch at once.</summary>
    public Result<IReadOnlyList<BranchClosure>> CloseBranches(IReadOnlyCollection<Guid> branchIds, DateRange dates, string? reason, DateTimeOffset now)
    {
        if (branchIds.Count == 0)
        {
            return Result.Failure<IReadOnlyList<BranchClosure>>("Choose at least one branch.");
        }

        if (!branchIds.All(branchId => FindBranch(branchId) is not null))
        {
            return Result.Failure<IReadOnlyList<BranchClosure>>(BranchNotFound);
        }

        if ((DatesProblem(dates, now) ?? ReasonProblem(reason)) is { } problem)
        {
            return Result.Failure<IReadOnlyList<BranchClosure>>(problem);
        }

        var closures = branchIds.Distinct().Select(branchId => new BranchClosure(branchId, dates, reason, now)).ToList();
        closures.ForEach(closure => Add(_closures, closure));
        return Result.Of<IReadOnlyList<BranchClosure>>(closures);
    }

    public Result RemoveClosure(Guid closureId)
    {
        if (FindClosure(closureId) is not { } closure)
        {
            return Result.Failure("That closed day no longer exists. Refresh the page.");
        }

        Remove(_closures, closure);
        return Result.Success;
    }

    /// <summary>Replaces the branch's hours on one date; no ranges puts the date back on the weekly hours.</summary>
    public Result SetSpecialHours(Guid branchId, DateOnly date, IReadOnlyList<TimeOfDayRange> hours, DateTimeOffset now)
    {
        if (FindBranch(branchId) is null)
        {
            return Result.Failure(BranchNotFound);
        }

        if (date < Today(now))
        {
            return Result.Failure("Choose a date from today on.");
        }

        if (hours.Count > WeeklyHours.MaxRangesPerDay)
        {
            return Result.Failure($"A day has at most {WeeklyHours.MaxRangesPerDay} time ranges.");
        }

        if (TimeOfDayRange.FirstOverlap(hours) is { } overlap)
        {
            return Result.Failure($"{overlap.First} and {overlap.Second} overlap.");
        }

        foreach (var row in _specialHours.Where(row => row.BranchId == branchId && row.Date == date).ToList())
        {
            Remove(_specialHours, row);
        }

        foreach (var time in hours)
        {
            Add(_specialHours, new SpecialHours(branchId, date, time, now));
        }

        return Result.Success;
    }

    /// <summary>Blocks time for the whole branch, given on the client's clock.</summary>
    public Result<BranchBlockedTime> BlockTime(Guid branchId, DateTime localStart, DateTime localEnd, string? reason, DateTimeOffset now)
    {
        if (FindBranch(branchId) is null)
        {
            return Result.Failure<BranchBlockedTime>(BranchNotFound);
        }

        if ((TimeProblem(localStart, localEnd, now, out var time) ?? ReasonProblem(reason)) is { } problem)
        {
            return Result.Failure<BranchBlockedTime>(problem);
        }

        var blocked = new BranchBlockedTime(branchId, time, reason, now);
        Add(_blockedTimes, blocked);
        return Result.Of(blocked);
    }

    public Result RemoveBlockedTime(Guid blockedTimeId)
    {
        if (FindBlockedTime(blockedTimeId) is not { } blocked)
        {
            return Result.Failure("That blocked time no longer exists. Refresh the page.");
        }

        Remove(_blockedTimes, blocked);
        return Result.Success;
    }

    /// <summary>Adds time off for a staff member, given on the client's clock.</summary>
    public Result<StaffTimeOff> AddTimeOff(Guid staffId, DateTime localStart, DateTime localEnd, string? reason, DateTimeOffset now)
    {
        if (FindStaff(staffId) is null)
        {
            return Result.Failure<StaffTimeOff>(StaffNotFound);
        }

        if ((TimeProblem(localStart, localEnd, now, out var time) ?? ReasonProblem(reason)) is { } problem)
        {
            return Result.Failure<StaffTimeOff>(problem);
        }

        var timeOff = new StaffTimeOff(staffId, time, reason, now);
        Add(_timeOff, timeOff);
        return Result.Of(timeOff);
    }

    public Result RemoveTimeOff(Guid timeOffId)
    {
        if (FindTimeOff(timeOffId) is not { } timeOff)
        {
            return Result.Failure("That time off no longer exists. Refresh the page.");
        }

        Remove(_timeOff, timeOff);
        return Result.Success;
    }

    private const string BranchNotFound = "That branch no longer exists. Refresh the page.";
    private const string StaffNotFound = "That staff member no longer exists. Refresh the page.";

    private string? DatesProblem(DateRange dates, DateTimeOffset now) =>
        dates.First < Today(now) ? "Choose dates from today on."
        : dates.Days > MaxDays ? $"One entry covers at most {MaxDays} days. Add another for the rest."
        : null;

    private string? TimeProblem(DateTime localStart, DateTime localEnd, DateTimeOffset now, out InstantRange time)
    {
        time = default;
        var start = LocalTimes.ToUtc(Zone, localStart);
        var end = LocalTimes.ToUtc(Zone, localEnd);
        if (end <= start)
        {
            return "The end must be after the start.";
        }

        if (end <= now)
        {
            return "That time is already over.";
        }

        if (end - start > TimeSpan.FromDays(MaxDays))
        {
            return $"One entry covers at most {MaxDays} days. Add another for the rest.";
        }

        time = new InstantRange(start, end);
        return null;
    }

    private static string? ReasonProblem(string? reason) =>
        ScheduleText.IsValidReason(reason) ? null : $"The reason is at most {ScheduleText.MaxReasonLength} characters.";

    private void Add<T>(List<T> list, T entity)
        where T : ClientOwnedEntity
    {
        entity.AssignToClient(ClientId);
        list.Add(entity);
        _added.Add(entity);
    }

    private void Remove<T>(List<T> list, T entity)
        where T : ClientOwnedEntity
    {
        list.Remove(entity);

        // A row added and removed in the same change was never saved.
        if (!_added.Remove(entity))
        {
            _removed.Add(entity);
        }
    }
}
