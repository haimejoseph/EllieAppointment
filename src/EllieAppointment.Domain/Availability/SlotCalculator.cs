namespace EllieAppointment.Domain.Availability;

/// <summary>
/// Finds the start times a customer can choose. Works in UTC instants; the client's time zone is used only to turn
/// opening hours and dates into instants and back.
/// <list type="bullet">
/// <item>A staff member's free time is the branch's open time (weekly or special hours, minus closures and blocked
/// time), cut down to their own hours when they have them, minus their time off and existing appointments.</item>
/// <item>A slot is offered when the appointment with its buffers fits inside one stretch of a staff member's free time,
/// so buffers are working time too: they never reach outside the hours or into another appointment or its buffers.</item>
/// <item>Start times step by the slot interval from local midnight (09:00, 09:30, ...), start no sooner than the
/// minimum notice, and fall on dates from today up to the days-ahead limit.</item>
/// <item>On the night clocks fall back, the repeated hour is offered once.</item>
/// </list>
/// <see cref="FreeStaffAt"/> checks one exact start for the business's own changes, with the same working time but
/// without the customer rules.
/// </summary>
public static class SlotCalculator
{
    public static IReadOnlyList<AvailableSlot> Find(SlotSearch search)
    {
        var zone = search.Zone;
        var today = LocalTimes.DateOf(zone, search.Now);
        var from = search.From < today ? today : search.From;
        var lastBookable = today.AddDays(search.Rules.MaxDaysAhead);
        var to = search.To > lastBookable ? lastBookable : search.To;
        if (to < from || search.Staff.Count == 0)
        {
            return [];
        }

        var freeTime = FreeTimes(search, from, to);

        var earliestStart = search.Now.AddMinutes(search.Rules.MinimumNoticeMinutes);
        var slots = new List<AvailableSlot>();
        var previousStart = DateTimeOffset.MinValue;
        foreach (var date in Dates(from, to))
        {
            for (var minute = 0; minute < TimeOfDayRange.MinutesPerDay; minute += search.Rules.SlotIntervalMinutes)
            {
                var start = LocalTimes.ToUtc(zone, date, minute);

                // Skipped clock times land on later ones (02:30 becomes 03:30 when clocks jump forward); offer each instant once.
                if (start <= previousStart)
                {
                    continue;
                }

                previousStart = start;
                if (start < earliestStart)
                {
                    continue;
                }

                var free = FreeAt(freeTime, search.Service, start);
                if (free.Count > 0)
                {
                    slots.Add(new AvailableSlot(start, start.AddMinutes(search.Service.DurationMinutes), LocalTimes.ToLocal(zone, start), free));
                }
            }
        }

        return slots;
    }

    /// <summary>
    /// The staff who can take an appointment at exactly <paramref name="start"/>: it fits, with its buffers, in one
    /// stretch of their working time (hours, closures, blocked time, time off) and misses their appointments. The
    /// customer rules (minimum notice, days ahead, slot interval) do not apply, and the start may be earlier today,
    /// so the business can enter a walk-in at 10:07. <see cref="SlotSearch.From"/> and <see cref="SlotSearch.To"/>
    /// are ignored.
    /// </summary>
    public static IReadOnlyList<Guid> FreeStaffAt(SlotSearch search, DateTimeOffset start)
    {
        var date = LocalTimes.DateOf(search.Zone, start);
        return FreeAt(FreeTimes(search, date, date), search.Service, start);
    }

    private static List<(Guid StaffId, IReadOnlyList<InstantRange> Free)> FreeTimes(SlotSearch search, DateOnly from, DateOnly to)
    {
        // One day either side, because buffers and shifts that end at midnight reach into the neighbouring days.
        var days = Dates(from.AddDays(-1), to.AddDays(1));
        var branchOpen = InstantRanges.Subtract(
            days.SelectMany(date => search.Branch.HoursOn(date).Select(time => LocalTimes.ToUtc(search.Zone, date, time))),
            search.Branch.BlockedTimes);
        return search.Staff
            .Select(staff => (staff.StaffId, FreeTime(staff, branchOpen, days, search.Zone)))
            .ToList();
    }

    private static List<Guid> FreeAt(List<(Guid StaffId, IReadOnlyList<InstantRange> Free)> freeTime, ServiceTiming service, DateTimeOffset start)
    {
        var needed = new InstantRange(
            start.AddMinutes(-service.BufferBeforeMinutes),
            start.AddMinutes(service.DurationMinutes + service.BufferAfterMinutes));
        return freeTime.Where(staff => InstantRanges.Covers(staff.Free, needed)).Select(staff => staff.StaffId).ToList();
    }

    private static IReadOnlyList<InstantRange> FreeTime(StaffCalendar staff, IReadOnlyList<InstantRange> branchOpen, IReadOnlyList<DateOnly> days, TimeZoneInfo zone)
    {
        var working = staff.OwnHours is { } own
            ? InstantRanges.Intersect(branchOpen, days.SelectMany(date => own.On(date.DayOfWeek).Select(time => LocalTimes.ToUtc(zone, date, time))))
            : branchOpen;
        return InstantRanges.Subtract(working, staff.TimeOff.Concat(staff.Busy));
    }

    private static List<DateOnly> Dates(DateOnly first, DateOnly last) =>
        Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(first.AddDays).ToList();
}
