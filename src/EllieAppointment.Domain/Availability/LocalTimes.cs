namespace EllieAppointment.Domain.Availability;

/// <summary>
/// Converts between the client's wall-clock time and UTC. Every client has one IANA time zone; storage is UTC.
/// <para>
/// Daylight saving makes some wall-clock times special, and they are resolved the way most calendar software does:
/// a time the clock skips (02:30 when clocks jump from 02:00 to 03:00) moves forward by the length of the jump, and a
/// time that happens twice (01:30 when clocks fall back) means the first one.
/// </para>
/// </summary>
public static class LocalTimes
{
    public static TimeZoneInfo Zone(string timeZoneId) => TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

    public static DateTimeOffset ToUtc(TimeZoneInfo zone, DateOnly date, int minuteOfDay) =>
        ToUtc(zone, date.ToDateTime(TimeOnly.MinValue).AddMinutes(minuteOfDay));

    public static DateTimeOffset ToUtc(TimeZoneInfo zone, DateTime local)
    {
        var wallClock = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        if (zone.IsInvalidTime(wallClock))
        {
            // The offset in force before the jump; reading the skipped time with it lands as far past the jump as
            // the time was past its start. Transitions are never closer together than a few hours.
            var offsetBefore = zone.GetUtcOffset(wallClock.AddHours(-3));
            return new DateTimeOffset(wallClock - offsetBefore, TimeSpan.Zero);
        }

        if (zone.IsAmbiguousTime(wallClock))
        {
            var largestOffset = zone.GetAmbiguousTimeOffsets(wallClock).Max();
            return new DateTimeOffset(wallClock - largestOffset, TimeSpan.Zero);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(wallClock, zone), TimeSpan.Zero);
    }

    /// <summary>The wall-clock time in the zone, without an offset.</summary>
    public static DateTime ToLocal(TimeZoneInfo zone, DateTimeOffset utc) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(utc, zone).DateTime, DateTimeKind.Unspecified);

    public static DateOnly DateOf(TimeZoneInfo zone, DateTimeOffset utc) => DateOnly.FromDateTime(ToLocal(zone, utc));

    /// <summary>The real time of a range of clock time on a date; usually as long as it reads, an hour off on the days clocks change.</summary>
    public static InstantRange ToUtc(TimeZoneInfo zone, DateOnly date, TimeOfDayRange time) =>
        new(ToUtc(zone, date, time.StartMinute), ToUtc(zone, date, time.EndMinute));
}
