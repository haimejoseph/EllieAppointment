using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class LocalTimesTests
{
    private static readonly DateOnly _springForward = new(2026, 3, 8);
    private static readonly DateOnly _fallBack = new(2026, 11, 1);

    [Fact]
    public void Manila_is_eight_hours_ahead_of_UTC_all_year()
    {
        Clock.At(Clock.Manila, new DateOnly(2026, 12, 8), "09:00").Should().Be(Clock.Utc("2026-12-08T01:00:00Z"));
        Clock.At(Clock.Manila, new DateOnly(2026, 6, 8), "09:00").Should().Be(Clock.Utc("2026-06-08T01:00:00Z"));
    }

    [Fact]
    public void An_early_morning_in_Manila_is_the_previous_day_in_UTC()
    {
        var utc = Clock.At(Clock.Manila, new DateOnly(2026, 12, 8), "07:00");

        utc.Should().Be(Clock.Utc("2026-12-07T23:00:00Z"));
        LocalTimes.DateOf(Clock.Manila, utc).Should().Be(new DateOnly(2026, 12, 8));
        LocalTimes.ToLocal(Clock.Manila, utc).Should().Be(new DateTime(2026, 12, 8, 7, 0, 0));
    }

    [Fact]
    public void The_offset_follows_daylight_saving()
    {
        Clock.At(Clock.NewYork, _springForward.AddDays(-1), "09:00").Should().Be(Clock.Utc("2026-03-07T14:00:00Z"), "EST is UTC-5");
        Clock.At(Clock.NewYork, _springForward, "09:00").Should().Be(Clock.Utc("2026-03-08T13:00:00Z"), "EDT is UTC-4");
        Clock.At(Clock.NewYork, _fallBack, "09:00").Should().Be(Clock.Utc("2026-11-01T14:00:00Z"));
    }

    [Fact]
    public void A_time_the_clock_skips_moves_forward_by_the_jump()
    {
        Clock.At(Clock.NewYork, _springForward, "01:59").Should().Be(Clock.Utc("2026-03-08T06:59:00Z"));
        Clock.At(Clock.NewYork, _springForward, "02:00").Should().Be(Clock.Utc("2026-03-08T07:00:00Z"), "the same instant as 03:00");
        Clock.At(Clock.NewYork, _springForward, "02:30").Should().Be(Clock.Utc("2026-03-08T07:30:00Z"), "the same instant as 03:30");
        Clock.At(Clock.NewYork, _springForward, "03:00").Should().Be(Clock.Utc("2026-03-08T07:00:00Z"));
    }

    [Fact]
    public void A_time_that_happens_twice_means_the_first_one()
    {
        Clock.At(Clock.NewYork, _fallBack, "01:30").Should().Be(Clock.Utc("2026-11-01T05:30:00Z"), "01:30 EDT, before clocks fall back");
        Clock.At(Clock.NewYork, _fallBack, "02:00").Should().Be(Clock.Utc("2026-11-01T07:00:00Z"), "02:00 EST, after");
    }

    [Fact]
    public void Days_are_23_or_25_hours_long_when_clocks_change()
    {
        LocalTimes.ToUtc(Clock.NewYork, _springForward, Clock.Range("00:00-24:00")).Should().Match<InstantRange>(day => day.End - day.Start == TimeSpan.FromHours(23));
        LocalTimes.ToUtc(Clock.NewYork, _fallBack, Clock.Range("00:00-24:00")).Should().Match<InstantRange>(day => day.End - day.Start == TimeSpan.FromHours(25));
        LocalTimes.ToUtc(Clock.Manila, _fallBack, Clock.Range("00:00-24:00")).Should().Match<InstantRange>(day => day.End - day.Start == TimeSpan.FromHours(24));
    }
}
