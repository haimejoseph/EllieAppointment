using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Email;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Appointments;

/// <param name="BranchId">Where.</param>
/// <param name="ServiceId">What.</param>
/// <param name="StaffId">Who, or null for whoever is free (the assignment rule picks).</param>
/// <param name="LocalStart">The start on the client's clock; any minute from today on.</param>
/// <param name="Name">The customer's name.</param>
/// <param name="Email">Required, as for online appointments: the customer record and the private link go by it.</param>
/// <param name="Mobile">Required.</param>
/// <param name="Notes">Optional.</param>
public sealed record NewAppointmentInput(Guid BranchId, Guid ServiceId, Guid? StaffId, DateTime LocalStart, string? Name, string? Email, string? Mobile, string? Notes);

/// <param name="BranchId">One branch, or null for every branch the admin may see.</param>
/// <param name="StaffId">One staff member's.</param>
/// <param name="Status">One status.</param>
/// <param name="From">The first date, on the client's clock.</param>
/// <param name="To">The last date.</param>
/// <param name="Search">Part of the customer's name, email, or mobile number.</param>
/// <param name="UpcomingOnly">Only appointments that have not ended and keep their time (ignores the dates and status).</param>
public sealed record AppointmentListQuery(Guid? BranchId, Guid? StaffId, AppointmentStatus? Status, DateOnly From, DateOnly To, string? Search, bool UpcomingOnly = false);

/// <param name="Appointments">Soonest first.</param>
/// <param name="IsTruncated">More matched than are shown; narrow the filters.</param>
public sealed record AppointmentList(IReadOnlyList<AppointmentView> Appointments, bool IsTruncated);

/// <param name="Branch">The branch shown.</param>
/// <param name="TimeZone">The client's time zone.</param>
/// <param name="Today">Today in it.</param>
/// <param name="Staff">The branch's active staff, and anyone else with an appointment shown, by name.</param>
/// <param name="OpenHours">The branch's hours on each date shown (none when closed).</param>
/// <param name="Appointments">The appointments that keep their time, soonest first.</param>
public sealed record CalendarView(
    BranchDetails Branch,
    string TimeZone,
    DateOnly Today,
    IReadOnlyList<StaffChoice> Staff,
    IReadOnlyDictionary<DateOnly, IReadOnlyList<TimeOfDayRange>> OpenHours,
    IReadOnlyList<AppointmentView> Appointments);

/// <summary>
/// The appointments of the branches the signed-in admin may work with (all for the owner, their own for a branch
/// manager): the calendar and list, and the business's own changes. Every action checks the appointment's branch;
/// changes of time go through the double-booking guard, and the customer gets an email about each change.
/// </summary>
public sealed class AppointmentsHandler(
    IAppointmentStore store,
    IAppointmentQueries queries,
    ICatalogStore catalogStore,
    IScheduleStore scheduleStore,
    SlotFinder slots,
    BranchAccess access,
    IClientContext clientContext,
    IAuditLog audit,
    IEmailOutbox outbox,
    IClientSiteLinks siteLinks,
    TimeProvider timeProvider)
{
    public const int MaxCalendarDays = 31;
    public const int MaxListDays = 366;
    public const int ListLimit = 500;
    public const int SuggestionCount = 5;

    private const string NoAccess = "That appointment no longer exists or is not at one of your branches. Refresh the page.";

    public Task<IReadOnlyList<BranchDetails>> BranchesAsync(CancellationToken cancellationToken) => access.VisibleBranchesAsync(cancellationToken);

    /// <summary>Today on the client's clock.</summary>
    public async Task<DateOnly> TodayAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await catalogStore.LoadAsync(cancellationToken) is { } loaded
            ? LocalTimes.DateOf(LocalTimes.Zone(loaded.TimeZone), now)
            : DateOnly.FromDateTime(now.UtcDateTime);
    }

    /// <returns>The calendar, or null when the branch is not one the admin may see.</returns>
    public async Task<CalendarView?> CalendarAsync(Guid branchId, DateOnly from, DateOnly to, Guid? staffId, CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber >= MaxCalendarDays
            || (await access.VisibleBranchesAsync(cancellationToken)).SingleOrDefault(branch => branch.Id == branchId) is not { } branch
            || await catalogStore.LoadAsync(cancellationToken) is not { } loaded
            || await scheduleStore.LoadAsync(cancellationToken) is not { } schedule)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var zone = schedule.Zone;
        var appointments = (await queries.ListAsync(
                new AppointmentFilter([branchId], LocalTimes.ToUtc(zone, from, 0), LocalTimes.ToUtc(zone, to.AddDays(1), 0), StaffId: staffId, Statuses: Appointment.TimeHoldingStatuses),
                cancellationToken))
            .Where(appointment => appointment.HoldsTime(now))
            .Select(appointment => AdminAppointmentViews.View(appointment, loaded, now))
            .ToList();
        var shownStaff = appointments.Select(appointment => appointment.StaffId).ToHashSet();
        var staff = loaded.Catalog.StaffMembers
            .Where(member => (member.BranchId == branchId && member.IsActive) || shownStaff.Contains(member.Id))
            .Where(member => staffId is not { } only || member.Id == only)
            .OrderBy(member => member.Name)
            .Select(member => new StaffChoice(member.Id, member.Name))
            .ToList();
        var calendar = schedule.CalendarOf(branchId);
        var hours = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
            .Select(from.AddDays)
            .ToDictionary(date => date, calendar.HoursOn);
        return new CalendarView(branch, zone.Id, schedule.Today(now), staff, hours, appointments);
    }

    public async Task<AppointmentList> ListAsync(AppointmentListQuery query, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        var branchIds = query.BranchId is { } branchId ? allowed.Where(id => id == branchId).ToList() : allowed.ToList();
        if (branchIds.Count == 0 || query.To < query.From || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return new AppointmentList([], false);
        }

        var now = timeProvider.GetUtcNow();
        var zone = LocalTimes.Zone(loaded.TimeZone);
        var to = query.To.DayNumber - query.From.DayNumber >= MaxListDays ? query.From.AddDays(MaxListDays - 1) : query.To;
        var filter = query.UpcomingOnly
            ? new AppointmentFilter(
                branchIds,
                StartFrom: now.AddMinutes(-Domain.Catalog.Service.MaxDurationMinutes),
                StaffId: query.StaffId,
                Statuses: [AppointmentStatus.Confirmed, AppointmentStatus.Unverified],
                Search: query.Search,
                Limit: ListLimit + 1)
            : new AppointmentFilter(
                branchIds,
                LocalTimes.ToUtc(zone, query.From, 0),
                LocalTimes.ToUtc(zone, to.AddDays(1), 0),
                StaffId: query.StaffId,
                Statuses: query.Status is { } status ? [status] : null,
                Search: query.Search,
                Limit: ListLimit + 1);
        var found = (await queries.ListAsync(filter, cancellationToken))
            .Where(appointment => !query.UpcomingOnly || (appointment.EndUtc > now && appointment.HoldsTime(now)))
            .ToList();
        return new AppointmentList(
            found.Take(ListLimit).Select(appointment => AdminAppointmentViews.View(appointment, loaded, now)).ToList(),
            found.Count > ListLimit);
    }

    /// <returns>The appointment, or null when it is not at a branch the admin may see.</returns>
    public async Task<AppointmentView?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        await FindAllowedAsync(appointmentId, cancellationToken) is { } appointment && await catalogStore.LoadAsync(cancellationToken) is { } loaded
            ? AdminAppointmentViews.View(appointment, loaded, timeProvider.GetUtcNow())
            : null;

    /// <summary>The staff of one branch, or of every branch the admin may see, inactive ones too, for filters.</summary>
    public async Task<IReadOnlyList<StaffChoice>> StaffOfAsync(Guid? branchId, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        if (await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return [];
        }

        return loaded.Catalog.StaffMembers
            .Where(member => allowed.Contains(member.BranchId) && (branchId is not { } only || member.BranchId == only))
            .OrderBy(member => member.Name)
            .Select(member => new StaffChoice(member.Id, member.IsActive ? member.Name : $"{member.Name} (inactive)"))
            .ToList();
    }

    /// <summary>The services at a branch and who performs them, for a new appointment.</summary>
    public async Task<IReadOnlyList<OfferedService>> ServicesAtAsync(Guid branchId, CancellationToken cancellationToken) =>
        (await AllowedBranchesAsync(cancellationToken)).Contains(branchId) ? await slots.OfferedAtAsync(branchId, cancellationToken) : [];

    /// <summary>Who could take the appointment instead: active staff of its branch who perform its service.</summary>
    public async Task<IReadOnlyList<StaffChoice>> StaffForAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        if (await FindAllowedAsync(appointmentId, cancellationToken) is not { } appointment || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return [];
        }

        var catalog = loaded.Catalog;
        var serviceId = appointment.Services[0].ServiceId;
        return catalog.StaffMembers
            .Where(member => member.IsActive && member.BranchId == appointment.BranchId && catalog.ServicesOf(member.Id).Contains(serviceId))
            .OrderBy(member => member.Name)
            .Select(member => new StaffChoice(member.Id, member.Name))
            .ToList();
    }

    /// <summary>Free start times on a date, as a guide for a new appointment.</summary>
    public async Task<IReadOnlyList<AvailableSlot>> FreeStartsAsync(Guid branchId, Guid serviceId, Guid? staffId, DateOnly date, CancellationToken cancellationToken)
    {
        if (!(await AllowedBranchesAsync(cancellationToken)).Contains(branchId))
        {
            return [];
        }

        var found = await slots.FreeStartsAsync(new PlacementQuery(branchId, serviceId, staffId), date, cancellationToken);
        return found.Succeeded ? found.Value! : [];
    }

    /// <summary>Free start times on a date for moving an appointment, its own time not counted as busy.</summary>
    public async Task<IReadOnlyList<AvailableSlot>> FreeStartsForMoveAsync(Guid appointmentId, Guid staffId, DateOnly date, CancellationToken cancellationToken)
    {
        if (await FindAllowedAsync(appointmentId, cancellationToken) is not { } appointment)
        {
            return [];
        }

        var found = await slots.FreeStartsAsync(Placement(appointment, staffId), date, cancellationToken);
        return found.Succeeded ? found.Value! : [];
    }

    /// <summary>
    /// A walk-in or phone appointment: confirmed at once, no code. The customer gets the confirmation with their
    /// private link, as online.
    /// </summary>
    public async Task<Result<Guid>> BookAsync(NewAppointmentInput input, CancellationToken cancellationToken)
    {
        if (ContactInput.Problem(input.Name, input.Email, input.Mobile, mobileRequired: true, acceptedPrivacyNotice: true, out var email) is { } problem)
        {
            return Result.Failure<Guid>(problem.Replace("your", "the customer's", StringComparison.Ordinal));
        }

        if (input.Notes?.Trim().Length > Appointment.MaxNotesLength)
        {
            return Result.Failure<Guid>($"Notes can be up to {Appointment.MaxNotesLength} characters.");
        }

        if (!(await AllowedBranchesAsync(cancellationToken)).Contains(input.BranchId) || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<Guid>("You cannot add appointments at that branch.");
        }

        var start = LocalTimes.ToUtc(LocalTimes.Zone(loaded.TimeZone), input.LocalStart);
        var free = await slots.FreeStaffAtAsync(new PlacementQuery(input.BranchId, input.ServiceId, input.StaffId), start, cancellationToken);
        if (!free.Succeeded)
        {
            return Result.Failure<Guid>(free.Error!);
        }

        var service = loaded.Catalog.FindService(input.ServiceId)!;
        var contact = new ContactDetails(input.Name!, email, input.Mobile!, input.Notes);
        var now = timeProvider.GetUtcNow();
        foreach (var member in free.Value!)
        {
            var token = Secrets.NewToken();
            var appointment = Appointment.Book(input.BranchId, member.Id, service, start, contact, token, now);
            if (await store.AddBookedAsync(appointment, cancellationToken) != HoldOutcome.Held)
            {
                continue;
            }

            await audit.RecordAsync(clientContext.ClientId, AuditActions.AppointmentBooked, $"Added an appointment: {Describe(appointment, loaded)}.", appointment.Id, cancellationToken);
            if (AppointmentSummaries.Describe(appointment, loaded) is { } summary)
            {
                var site = await siteLinks.SiteUrlAsync(cancellationToken);
                await outbox.QueueAsync(AppointmentEmails.Confirmation(summary, site is null ? null : new Uri(site, $"my-appointment/{token}")), EmailKind.Confirmation, cancellationToken);
            }

            return Result.Of(appointment.Id);
        }

        return Result.Failure<Guid>(IAppointmentStore.TimeTaken);
    }

    /// <summary>
    /// Reschedules or reassigns (or both): any active staff member of the appointment's branch who performs its
    /// service, at a time in their working hours that is free, from today on. The customer is told by email.
    /// </summary>
    public async Task<Result> MoveAsync(Guid appointmentId, Guid staffId, DateTime localStart, CancellationToken cancellationToken)
    {
        if (await FindAllowedAsync(appointmentId, cancellationToken) is not { } appointment || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure(NoAccess);
        }

        var zone = LocalTimes.Zone(loaded.TimeZone);
        var start = LocalTimes.ToUtc(zone, localStart);
        var free = await slots.FreeStaffAtAsync(Placement(appointment, staffId), start, cancellationToken);
        if (!free.Succeeded)
        {
            return free;
        }

        var before = Describe(appointment, loaded);
        var previousStart = LocalTimes.ToLocal(zone, appointment.StartUtc);
        var now = timeProvider.GetUtcNow();
        var moved = await store.ChangeTimeAsync(appointmentId, staffId, changing => changing.MoveTo(staffId, start, now), cancellationToken);
        if (!moved.Succeeded)
        {
            return moved;
        }

        var after = (await store.FindAsync(appointmentId, cancellationToken))!;
        await audit.RecordAsync(clientContext.ClientId, AuditActions.AppointmentMoved, $"Changed an appointment from {before} to {Describe(after, loaded)}.", appointmentId, cancellationToken);
        if (AppointmentSummaries.Describe(after, loaded) is { } summary)
        {
            await outbox.QueueAsync(AppointmentEmails.Moved(summary, previousStart, byCustomer: false), EmailKind.Changed, cancellationToken);
        }

        return Result.Success;
    }

    /// <summary>
    /// Cancels a confirmed appointment and emails the customer, with a few free times for the same service when
    /// <paramref name="suggestTimes"/> is set.
    /// </summary>
    /// <param name="appointmentId">The appointment.</param>
    /// <param name="suggestTimes">Whether the email suggests new times.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <param name="avoid">Time about to be blocked, which the suggestions must miss.</param>
    public async Task<Result> CancelAsync(Guid appointmentId, bool suggestTimes, CancellationToken cancellationToken, InstantRange? avoid = null)
    {
        if (await FindAllowedAsync(appointmentId, cancellationToken) is not { } appointment || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure(NoAccess);
        }

        var now = timeProvider.GetUtcNow();
        var cancelled = await store.UpdateAsync(appointmentId, changing => changing.Cancel(CancelledBy.Business, now), cancellationToken);
        if (!cancelled.Succeeded)
        {
            return cancelled;
        }

        await audit.RecordAsync(clientContext.ClientId, AuditActions.AppointmentCancelled, $"Cancelled an appointment: {Describe(appointment, loaded)}.", appointmentId, cancellationToken);
        if (AppointmentSummaries.Describe(appointment, loaded) is not { } summary)
        {
            return Result.Success;
        }

        IReadOnlyList<DateTime> suggestions = [];
        Uri? bookingLink = null;
        if (suggestTimes)
        {
            var zone = LocalTimes.Zone(loaded.TimeZone);
            var today = LocalTimes.DateOf(zone, now);
            var from = LocalTimes.DateOf(zone, appointment.StartUtc) is var date && date > today ? date : today;
            var serviceId = appointment.Services[0].ServiceId;
            suggestions = (await slots.SuggestAsync(appointment.BranchId, serviceId, from, SuggestionCount, avoid, cancellationToken))
                .Select(slot => slot.LocalStart)
                .ToList();
            if (await siteLinks.SiteUrlAsync(cancellationToken) is { } site && loaded.Catalog.IsBookable(appointment.BranchId, serviceId))
            {
                bookingLink = new Uri(site, $"appointment/{Uri.EscapeDataString(summary.BranchSlug)}/{serviceId}");
            }
        }

        await outbox.QueueAsync(AppointmentEmails.CancelledByBusiness(summary, suggestions, bookingLink), EmailKind.Cancelled, cancellationToken);
        return Result.Success;
    }

    public Task<Result> MarkCompletedAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        ChangeAsync(appointmentId, (appointment, now) => appointment.MarkCompleted(now), AuditActions.AppointmentCompleted, "Marked completed", cancellationToken);

    public Task<Result> MarkNoShowAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        ChangeAsync(appointmentId, (appointment, now) => appointment.MarkNoShow(now), AuditActions.AppointmentNoShow, "Marked a no-show", cancellationToken);

    private async Task<Result> ChangeAsync(Guid appointmentId, Func<Appointment, DateTimeOffset, Result> change, string action, string verb, CancellationToken cancellationToken)
    {
        if (await FindAllowedAsync(appointmentId, cancellationToken) is not { } appointment || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure(NoAccess);
        }

        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateAsync(appointmentId, changing => change(changing, now), cancellationToken);
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, action, $"{verb}: {Describe(appointment, loaded)}.", appointmentId, cancellationToken);
        }

        return result;
    }

    private static PlacementQuery Placement(Appointment appointment, Guid staffId)
    {
        var line = appointment.Services[0];
        return new PlacementQuery(
            appointment.BranchId,
            line.ServiceId,
            staffId,
            new ServiceTiming(line.DurationMinutes, line.BufferBeforeMinutes, line.BufferAfterMinutes),
            appointment.Id);
    }

    /// <summary>For audit entries, which hold no customer details: "Haircut on 8 Dec 2026 09:00 with Ana at Makati".</summary>
    private static string Describe(Appointment appointment, LoadedCatalog loaded)
    {
        var local = LocalTimes.ToLocal(LocalTimes.Zone(loaded.TimeZone), appointment.StartUtc);
        var staff = loaded.Catalog.FindStaff(appointment.StaffId)?.Name;
        var branch = loaded.Catalog.Branches.SingleOrDefault(candidate => candidate.Id == appointment.BranchId)?.Name;
        return $"{appointment.Services[0].ServiceName} on {ScheduleWords.Time(local)} with {staff} at {branch}";
    }

    private async Task<Appointment?> FindAllowedAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        await store.FindAsync(appointmentId, cancellationToken) is { } appointment && (await AllowedBranchesAsync(cancellationToken)).Contains(appointment.BranchId)
            ? appointment
            : null;

    private async Task<IReadOnlySet<Guid>> AllowedBranchesAsync(CancellationToken cancellationToken) =>
        (await access.VisibleBranchesAsync(cancellationToken)).Select(branch => branch.Id).ToHashSet();
}
