using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Availability;

/// <param name="DurationMinutes">The appointment as the customer sees it.</param>
/// <param name="BufferBeforeMinutes">Time the staff member needs before it.</param>
/// <param name="BufferAfterMinutes">Time the staff member needs after it.</param>
public sealed record ServiceTiming(int DurationMinutes, int BufferBeforeMinutes, int BufferAfterMinutes)
{
    public static ServiceTiming Of(Service service) => new(service.DurationMinutes, service.BufferBeforeMinutes, service.BufferAfterMinutes);
}

/// <summary>When a branch is open, before any staff member is considered.</summary>
/// <param name="OpeningHours">The usual weekly hours.</param>
/// <param name="SpecialHours">Hours that replace the weekly hours on a date.</param>
/// <param name="Closures">Whole days closed; they win over special hours.</param>
/// <param name="BlockedTimes">Time the whole branch takes no appointments.</param>
public sealed record BranchCalendar(
    WeeklyHours OpeningHours,
    IReadOnlyDictionary<DateOnly, IReadOnlyList<TimeOfDayRange>> SpecialHours,
    IReadOnlyList<DateRange> Closures,
    IReadOnlyList<InstantRange> BlockedTimes)
{
    public IReadOnlyList<TimeOfDayRange> HoursOn(DateOnly date) =>
        Closures.Any(closure => closure.Contains(date)) ? []
        : SpecialHours.TryGetValue(date, out var special) ? special
        : OpeningHours.On(date.DayOfWeek);
}

/// <param name="StaffId">The staff member.</param>
/// <param name="OwnHours">Their own weekly hours, or null when they work whenever the branch is open.</param>
/// <param name="TimeOff">Time they are away.</param>
/// <param name="Busy">Their existing appointments, each including its service's buffers.</param>
public sealed record StaffCalendar(Guid StaffId, WeeklyHours? OwnHours, IReadOnlyList<InstantRange> TimeOff, IReadOnlyList<InstantRange> Busy);

/// <param name="Zone">The client's time zone.</param>
/// <param name="Now">The current instant.</param>
/// <param name="Rules">The branch's appointment rules.</param>
/// <param name="Service">The service's length and buffers.</param>
/// <param name="Branch">The branch's hours.</param>
/// <param name="Staff">The staff to consider: one person, or every qualified person for "Any available".</param>
/// <param name="From">The first date wanted, in the client's time zone.</param>
/// <param name="To">The last date wanted, in the client's time zone.</param>
public sealed record SlotSearch(
    TimeZoneInfo Zone,
    DateTimeOffset Now,
    AppointmentRules Rules,
    ServiceTiming Service,
    BranchCalendar Branch,
    IReadOnlyList<StaffCalendar> Staff,
    DateOnly From,
    DateOnly To);

/// <param name="Start">When the appointment starts, as the customer sees it.</param>
/// <param name="End">When it ends, buffers not included.</param>
/// <param name="LocalStart">The start on the client's clock, for display.</param>
/// <param name="StaffIds">Everyone free for the whole appointment and its buffers; never empty.</param>
public sealed record AvailableSlot(DateTimeOffset Start, DateTimeOffset End, DateTime LocalStart, IReadOnlyList<Guid> StaffIds);
