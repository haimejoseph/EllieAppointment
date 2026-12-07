using System.Globalization;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Availability;

/// <param name="Id">The entry, to remove it.</param>
/// <param name="Start">The start on the client's clock.</param>
/// <param name="End">The end on the client's clock.</param>
/// <param name="Reason">Optional plain text.</param>
public sealed record TimeBlockView(Guid Id, DateTime Start, DateTime End, string? Reason);

/// <param name="Id">The closure, to remove it.</param>
/// <param name="FirstDate">The first closed day.</param>
/// <param name="LastDate">The last closed day.</param>
/// <param name="Reason">Optional plain text.</param>
public sealed record ClosureView(Guid Id, DateOnly FirstDate, DateOnly LastDate, string? Reason);

/// <param name="Date">The date.</param>
/// <param name="Hours">The hours that replace the weekly hours on it.</param>
public sealed record SpecialHoursView(DateOnly Date, IReadOnlyList<TimeOfDayRange> Hours);

/// <summary>A branch's working times for the admin pages, on the client's clock; only what has not ended.</summary>
/// <param name="Branch">The branch.</param>
/// <param name="TimeZone">The client's time zone, shown next to times.</param>
/// <param name="Today">Today in that zone.</param>
/// <param name="OpeningHours">The weekly hours.</param>
/// <param name="Rules">The appointment rules.</param>
/// <param name="Closures">Closed days, soonest first.</param>
/// <param name="SpecialHours">Dates with special hours, soonest first.</param>
/// <param name="BlockedTimes">Blocked time, soonest first.</param>
public sealed record BranchScheduleView(
    BranchDetails Branch,
    string TimeZone,
    DateOnly Today,
    IReadOnlyList<WeeklyRange> OpeningHours,
    AppointmentRules Rules,
    IReadOnlyList<ClosureView> Closures,
    IReadOnlyList<SpecialHoursView> SpecialHours,
    IReadOnlyList<TimeBlockView> BlockedTimes);

/// <param name="StaffId">The staff member.</param>
/// <param name="Name">Their name.</param>
/// <param name="BranchName">Their branch.</param>
/// <param name="TimeZone">The client's time zone.</param>
/// <param name="Today">Today in that zone.</param>
/// <param name="OwnHours">Their own weekly hours, or null when they work whenever the branch is open.</param>
/// <param name="BranchHours">The branch's weekly hours, which also limit their own.</param>
/// <param name="TimeOff">Time off that has not ended, soonest first.</param>
public sealed record StaffScheduleView(
    Guid StaffId,
    string Name,
    string BranchName,
    string TimeZone,
    DateOnly Today,
    IReadOnlyList<WeeklyRange>? OwnHours,
    IReadOnlyList<WeeklyRange> BranchHours,
    IReadOnlyList<TimeBlockView> TimeOff);

/// <param name="BranchIds">The branches to close; the owner may give every branch.</param>
/// <param name="FirstDate">The first closed day, in the client's time zone.</param>
/// <param name="LastDate">The last closed day.</param>
/// <param name="Reason">Optional plain text, such as "Christmas".</param>
public sealed record ClosureInput(IReadOnlyCollection<Guid> BranchIds, DateOnly FirstDate, DateOnly LastDate, string? Reason);

/// <param name="Start">The start on the client's clock.</param>
/// <param name="End">The end on the client's clock.</param>
/// <param name="Reason">Optional plain text.</param>
public sealed record TimeBlockInput(DateTime Start, DateTime End, string? Reason);

/// <summary>Dates and times in audit summaries.</summary>
internal static class ScheduleWords
{
    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public static string Dates(DateOnly first, DateOnly last) => first == last ? $"on {Date(first)}" : $"from {Date(first)} to {Date(last)}";

    public static string Time(DateTime local) => local.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    public static TimeBlockView View(TimeZoneInfo zone, Guid id, InstantRange time, string? reason) =>
        new(id, LocalTimes.ToLocal(zone, time.Start), LocalTimes.ToLocal(zone, time.End), reason);
}
