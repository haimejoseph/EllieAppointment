using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Availability;

/// <param name="BranchId">Where.</param>
/// <param name="ServiceId">What.</param>
/// <param name="StaffId">Who, or null for "Any available".</param>
/// <param name="From">The first date wanted, in the client's time zone.</param>
/// <param name="To">The last date wanted.</param>
public sealed record SlotQuery(Guid BranchId, Guid ServiceId, Guid? StaffId, DateOnly From, DateOnly To);

/// <param name="Id">The staff member.</param>
/// <param name="Name">Their name.</param>
public sealed record StaffChoice(Guid Id, string Name);

/// <param name="Id">The service.</param>
/// <param name="Name">Its name.</param>
/// <param name="DurationMinutes">How long it takes.</param>
/// <param name="Staff">Who performs it at the branch.</param>
public sealed record OfferedService(Guid Id, string Name, int DurationMinutes, IReadOnlyList<StaffChoice> Staff);

/// <param name="Month">The first day of the month shown.</param>
/// <param name="Today">Today in the client's time zone; nothing earlier can be chosen.</param>
/// <param name="LastDate">The last date the branch takes appointments for (its days-ahead rule).</param>
/// <param name="Slots">The free start times in the month, from today to the last date.</param>
public sealed record MonthSlots(DateOnly Month, DateOnly Today, DateOnly LastDate, IReadOnlyList<AvailableSlot> Slots);

/// <param name="Branch">Where.</param>
/// <param name="Service">What.</param>
/// <param name="Zone">The client's time zone.</param>
/// <param name="Slot">The chosen time, or null when it is not free (any more).</param>
/// <param name="Staff">
/// Who may take it, best first: the chosen person, or for "Any available" every free qualified person in the order
/// the assignment rule picks them. Empty when <paramref name="Slot"/> is null.
/// </param>
public sealed record SlotChoice(Branch Branch, Service Service, TimeZoneInfo Zone, AvailableSlot? Slot, IReadOnlyList<Staff> Staff);

/// <summary>An appointment being moved by its customer: its own time is free to it, and it keeps its booked length.</summary>
public sealed record OwnBooking(Guid AppointmentId, ServiceTiming Timing);

/// <param name="BranchId">Where.</param>
/// <param name="ServiceId">What.</param>
/// <param name="StaffId">One person, or null for everyone at the branch who performs the service.</param>
/// <param name="Timing">The length and buffers; null for the service's current ones. A moved appointment keeps those it was booked with.</param>
/// <param name="IgnoreAppointmentId">The appointment being moved: its own time is not busy.</param>
public sealed record PlacementQuery(Guid BranchId, Guid ServiceId, Guid? StaffId, ServiceTiming? Timing = null, Guid? IgnoreAppointmentId = null);

/// <summary>
/// The free start times of the current client for a service at a branch, never trusting what was asked: the service
/// must be bookable there, a chosen staff member must perform it there, and "Any available" considers only the
/// qualified active staff of that branch. Each person's appointments and unexpired holds, with their buffers, are
/// busy time. Used by the admin preview and the public appointment pages.
/// <para>
/// The business's own appointments and changes (<see cref="FreeStaffAtAsync"/>, <see cref="FreeStartsAsync"/>) must
/// fit the same working time, but the customer rules (minimum notice, days ahead, slot steps) do not apply, and anyone
/// active at the branch who performs the service may take them, even when the service is not offered online there.
/// </para>
/// </summary>
public sealed class SlotFinder(
    ICatalogStore catalogStore,
    IScheduleStore scheduleStore,
    IAppointmentStore appointmentStore,
    IStaffAssigner staffAssigner,
    TimeProvider timeProvider)
{
    /// <summary>The most dates one search covers, so a request cannot make the server work through a whole year.</summary>
    public const int MaxDays = 62;

    private const string NotFound = "This business could not be found.";

    /// <summary>The services customers can choose at the branch, each with the staff who perform it there.</summary>
    public async Task<IReadOnlyList<OfferedService>> OfferedAtAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if (await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return [];
        }

        var catalog = loaded.Catalog;
        return catalog.BookableServices(branchId)
            .OrderBy(service => service.Name)
            .Select(service => new OfferedService(
                service.Id,
                service.Name,
                service.DurationMinutes,
                catalog.QualifiedStaff(branchId, service.Id).OrderBy(member => member.Name).Select(member => new StaffChoice(member.Id, member.Name)).ToList()))
            .ToList();
    }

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

        if (await LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>(NotFound);
        }

        var search = await SearchAsync(loaded, query, cancellationToken);
        return search.Succeeded
            ? Result.Of(SlotCalculator.Find(search.Value!.Search))
            : Result.Failure<IReadOnlyList<AvailableSlot>>(search.Error!);
    }

    /// <summary>The free times of one month, limited to the dates a customer may choose.</summary>
    /// <param name="branchId">Where.</param>
    /// <param name="serviceId">What.</param>
    /// <param name="staffId">Who, or null for "Any available".</param>
    /// <param name="month">Any date in the month; null for the current month.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <param name="own">The customer's own appointment, when they move it: its time is not busy, and its booked length is used.</param>
    public async Task<Result<MonthSlots>> FindMonthAsync(Guid branchId, Guid serviceId, Guid? staffId, DateOnly? month, CancellationToken cancellationToken, OwnBooking? own = null)
    {
        if (await LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<MonthSlots>(NotFound);
        }

        var today = loaded.Schedule.Today(timeProvider.GetUtcNow());
        var lastDate = today.AddDays(loaded.Schedule.FindBranch(branchId)?.Rules.MaxDaysAhead ?? 0);
        var wanted = month ?? today;
        var first = new DateOnly(wanted.Year, wanted.Month, 1);
        var from = first < today ? today : first;
        var monthEnd = first.AddMonths(1).AddDays(-1);
        var to = monthEnd > lastDate ? lastDate : monthEnd;
        if (to < from)
        {
            return Result.Of(new MonthSlots(first, today, lastDate, []));
        }

        var search = await SearchAsync(loaded, new SlotQuery(branchId, serviceId, staffId, from, to), cancellationToken, own);
        return search.Succeeded
            ? Result.Of(new MonthSlots(first, today, lastDate, SlotCalculator.Find(search.Value!.Search)))
            : Result.Failure<MonthSlots>(search.Error!);
    }

    /// <summary>
    /// Checks again, on the server, a start time a customer chose: the service, branch, and staff member must still
    /// fit together, and the time must be one this search offers now. For "Any available", orders the free people by
    /// the assignment rule (fewest appointments that day, then random). When a customer moves their appointment,
    /// <paramref name="own"/> leaves its own time out of the busy time and keeps its booked length.
    /// </summary>
    public async Task<Result<SlotChoice>> ChooseAsync(Guid branchId, Guid serviceId, Guid? staffId, DateTimeOffset start, CancellationToken cancellationToken, OwnBooking? own = null)
    {
        if (await LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<SlotChoice>(NotFound);
        }

        var date = LocalTimes.DateOf(loaded.Schedule.Zone, start);
        var built = await SearchAsync(loaded, new SlotQuery(branchId, serviceId, staffId, date, date), cancellationToken, own);
        if (!built.Succeeded)
        {
            return Result.Failure<SlotChoice>(built.Error!);
        }

        var search = built.Value!;
        var slot = SlotCalculator.Find(search.Search).SingleOrDefault(candidate => candidate.Start == start);
        if (slot is null)
        {
            return Result.Of(new SlotChoice(search.Branch, search.Service, loaded.Schedule.Zone, null, []));
        }

        return Result.Of(new SlotChoice(search.Branch, search.Service, loaded.Schedule.Zone, slot, Ordered(loaded, search, slot.StaffIds, date)));
    }

    /// <summary>
    /// Who can take an appointment the business enters or moves at exactly <paramref name="start"/>, best first (the
    /// assignment rule, as for "Any available"). The start may be any minute from today on, earlier today included.
    /// </summary>
    /// <returns>The free staff, never empty; or why nobody fits, in words for the admin.</returns>
    public async Task<Result<IReadOnlyList<Staff>>> FreeStaffAtAsync(PlacementQuery query, DateTimeOffset start, CancellationToken cancellationToken)
    {
        if (await LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<IReadOnlyList<Staff>>(NotFound);
        }

        var date = LocalTimes.DateOf(loaded.Schedule.Zone, start);
        if (date < loaded.Schedule.Today(timeProvider.GetUtcNow()))
        {
            return Result.Failure<IReadOnlyList<Staff>>("Choose a time from today on.");
        }

        var built = await PlacementSearchAsync(loaded, query, date, cancellationToken);
        if (!built.Succeeded)
        {
            return Result.Failure<IReadOnlyList<Staff>>(built.Error!);
        }

        var search = built.Value!;
        var free = SlotCalculator.FreeStaffAt(search.Search, start);
        if (free.Count > 0)
        {
            return Result.Of(Ordered(loaded, search, free, date));
        }

        var withoutAppointments = search.Search with { Staff = [.. search.Search.Staff.Select(staff => staff with { Busy = [] })] };
        var working = SlotCalculator.FreeStaffAt(withoutAppointments, start).Count > 0;
        var who = query.StaffId is { } staffId ? loaded.Catalog.FindStaff(staffId)!.Name : "Nobody who performs this service";
        return Result.Failure<IReadOnlyList<Staff>>(working
            ? $"{who} {(query.StaffId is null ? "is free" : "has another appointment")} then. Choose another time{(query.StaffId is null ? "" : " or person")}."
            : $"{who} {(query.StaffId is null ? "works" : "is not working")} then (opening hours, closed days, blocked time, or time off). Choose another time{(query.StaffId is null ? "" : " or person")}.");
    }

    /// <summary>
    /// The free start times on one date for the business's own appointments, at the branch's slot interval and from
    /// now on, as a guide: the admin may also type any other time, which <see cref="FreeStaffAtAsync"/> checks.
    /// </summary>
    public async Task<Result<IReadOnlyList<AvailableSlot>>> FreeStartsAsync(PlacementQuery query, DateOnly date, CancellationToken cancellationToken)
    {
        if (await LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>(NotFound);
        }

        var built = await PlacementSearchAsync(loaded, query, date, cancellationToken);
        return built.Succeeded
            ? Result.Of(SlotCalculator.Find(built.Value!.Search))
            : Result.Failure<IReadOnlyList<AvailableSlot>>(built.Error!);
    }

    /// <summary>
    /// A few free start times customers could choose instead of a cancelled appointment: the first free time on each
    /// of the next days with any qualified staff member, on the customer rules, missing <paramref name="avoid"/> (time
    /// about to be blocked).
    /// </summary>
    public async Task<IReadOnlyList<AvailableSlot>> SuggestAsync(Guid branchId, Guid serviceId, DateOnly from, int count, InstantRange? avoid, CancellationToken cancellationToken)
    {
        if (await LoadAsync(cancellationToken) is not { } loaded)
        {
            return [];
        }

        var search = await SearchAsync(loaded, new SlotQuery(branchId, serviceId, null, from, from.AddDays(SuggestionDays - 1)), cancellationToken);
        if (!search.Succeeded)
        {
            return [];
        }

        return SlotCalculator.Find(search.Value!.Search)
            .Where(slot => avoid is not { } blocked || !new InstantRange(slot.Start, slot.End).Overlaps(blocked))
            .GroupBy(slot => DateOnly.FromDateTime(slot.LocalStart))
            .Select(day => day.First())
            .Take(count)
            .ToList();
    }

    /// <summary>How far ahead <see cref="SuggestAsync"/> looks.</summary>
    public const int SuggestionDays = 14;

    private sealed record Loaded(ServiceCatalog Catalog, ClientSchedule Schedule);

    private sealed record BuiltSearch(SlotSearch Search, Branch Branch, Service Service, IReadOnlyList<StaffBooking> Bookings);

    /// <summary>The staff ordered by the assignment rule: fewest appointments that day, then random.</summary>
    private IReadOnlyList<Staff> Ordered(Loaded loaded, BuiltSearch search, IReadOnlyList<Guid> staffIds, DateOnly date)
    {
        var appointmentsThatDay = search.Bookings
            .Where(booking => LocalTimes.DateOf(loaded.Schedule.Zone, booking.StartUtc) == date)
            .GroupBy(booking => booking.StaffId)
            .ToDictionary(group => group.Key, group => group.Count());
        var remaining = staffIds.ToList();
        var ordered = new List<Staff>();
        while (remaining.Count > 0)
        {
            var picked = staffAssigner.Pick(remaining, appointmentsThatDay);
            remaining.Remove(picked);
            ordered.Add(loaded.Catalog.FindStaff(picked)!);
        }

        return ordered;
    }

    /// <summary>A one-day search on the business's terms: active staff of the branch who perform the service, and no customer rules.</summary>
    private async Task<Result<BuiltSearch>> PlacementSearchAsync(Loaded loaded, PlacementQuery query, DateOnly date, CancellationToken cancellationToken)
    {
        var (catalog, schedule) = loaded;
        if (catalog.FindService(query.ServiceId) is not { } service || schedule.FindBranch(query.BranchId) is not { } branch)
        {
            return Result.Failure<BuiltSearch>(NotFound);
        }

        var staff = catalog.StaffMembers
            .Where(member => member.IsActive && member.BranchId == branch.Id && catalog.ServicesOf(member.Id).Contains(service.Id))
            .Where(member => query.StaffId is not { } staffId || member.Id == staffId)
            .ToList();
        if (staff.Count == 0)
        {
            return Result.Failure<BuiltSearch>(query.StaffId is null
                ? $"Nobody active at {branch.Name} performs {service.Name}."
                : $"That staff member is not active at {branch.Name} or does not perform {service.Name}.");
        }

        var rules = branch.Rules with { MinimumNoticeMinutes = 0, MaxDaysAhead = AppointmentRules.MaxBookingDays };
        return await BuildAsync(schedule, branch, service, staff, query.Timing ?? ServiceTiming.Of(service), rules, date, date, query.IgnoreAppointmentId, cancellationToken);
    }

    private async Task<Loaded?> LoadAsync(CancellationToken cancellationToken) =>
        await catalogStore.LoadAsync(cancellationToken) is { } catalog && await scheduleStore.LoadAsync(cancellationToken) is { } schedule
            ? new Loaded(catalog.Catalog, schedule)
            : null;

    private async Task<Result<BuiltSearch>> SearchAsync(Loaded loaded, SlotQuery query, CancellationToken cancellationToken, OwnBooking? own = null)
    {
        var (catalog, schedule) = loaded;
        var qualified = catalog.QualifiedStaff(query.BranchId, query.ServiceId);
        if (qualified.Count == 0 || catalog.FindService(query.ServiceId) is not { } service || schedule.FindBranch(query.BranchId) is not { } branch)
        {
            return Result.Failure<BuiltSearch>("That service is not offered at this branch.");
        }

        var staff = query.StaffId is { } staffId ? qualified.Where(member => member.Id == staffId).ToList() : qualified;
        if (staff.Count == 0)
        {
            return Result.Failure<BuiltSearch>("That staff member does not perform this service at this branch.");
        }

        return await BuildAsync(schedule, branch, service, staff, own?.Timing ?? ServiceTiming.Of(service), branch.Rules, query.From, query.To, own?.AppointmentId, cancellationToken);
    }

    private async Task<Result<BuiltSearch>> BuildAsync(
        ClientSchedule schedule,
        Branch branch,
        Service service,
        IReadOnlyList<Staff> staff,
        ServiceTiming timing,
        AppointmentRules rules,
        DateOnly from,
        DateOnly to,
        Guid? ignoreAppointmentId,
        CancellationToken cancellationToken)
    {
        // A day either side, like the slot calculator, because buffers and late shifts reach into neighbouring days.
        var bookings = (await appointmentStore.ListBookingsAsync(
                staff.Select(member => member.Id).ToList(),
                LocalTimes.ToUtc(schedule.Zone, from.AddDays(-1), 0),
                LocalTimes.ToUtc(schedule.Zone, to.AddDays(2), 0),
                cancellationToken))
            .Where(booking => booking.AppointmentId != ignoreAppointmentId)
            .ToList();

        var search = new SlotSearch(
            schedule.Zone,
            timeProvider.GetUtcNow(),
            rules,
            timing,
            schedule.CalendarOf(branch.Id),
            staff.Select(member => schedule.CalendarOfStaff(
                    member.Id,
                    bookings.Where(booking => booking.StaffId == member.Id).Select(booking => booking.BlockedTime).ToList()))
                .ToList(),
            from,
            to);
        return Result.Of(new BuiltSearch(search, branch, service, bookings));
    }
}
