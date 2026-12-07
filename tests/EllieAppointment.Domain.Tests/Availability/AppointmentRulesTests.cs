using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class AppointmentRulesTests
{
    [Fact]
    public void The_defaults_are_2_hours_notice_24_hours_cutoff_60_days_ahead_and_30_minute_slots()
    {
        AppointmentRules.Default.Should().Be(new AppointmentRules(MinimumNoticeMinutes: 120, CancellationCutoffHours: 24, MaxDaysAhead: 60, SlotIntervalMinutes: 30));
        AppointmentRules.Default.Problem().Should().BeNull();
    }

    [Fact]
    public void Rules_outside_their_limits_are_explained()
    {
        (AppointmentRules.Default with { MinimumNoticeMinutes = -1 }).Problem().Should().Contain("Minimum notice");
        (AppointmentRules.Default with { CancellationCutoffHours = 10_000 }).Problem().Should().Contain("cancellation cutoff");
        (AppointmentRules.Default with { MaxDaysAhead = 0 }).Problem().Should().Contain("days ahead");
        (AppointmentRules.Default with { SlotIntervalMinutes = 25 }).Problem().Should().Contain("slot interval");
        (AppointmentRules.Default with { MinimumNoticeMinutes = 0, SlotIntervalMinutes = 15, MaxDaysAhead = 365 }).Problem().Should().BeNull();
    }

    [Fact]
    public void Every_slot_interval_divides_a_day()
    {
        AppointmentRules.SlotIntervals.Should().OnlyContain(minutes => TimeOfDayRange.MinutesPerDay % minutes == 0);
    }
}
