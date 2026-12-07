using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class TimeOfDayRangeTests
{
    [Theory]
    [InlineData("9:00", 540)]
    [InlineData("09:30", 570)]
    [InlineData(" 17:45 ", 1065)]
    [InlineData("00:00", 0)]
    [InlineData("24:00", 1440)]
    public void Clock_times_are_read_in_hours_and_minutes(string text, int minute)
    {
        TimeOfDayRange.TryParseClock(text, out var parsed).Should().BeTrue();
        parsed.Should().Be(minute);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("9")]
    [InlineData("9:5")]
    [InlineData("09:60")]
    [InlineData("24:30")]
    [InlineData("-1:00")]
    [InlineData("9.30")]
    [InlineData("nine:00")]
    public void Anything_else_is_not_a_clock_time(string? text) =>
        TimeOfDayRange.TryParseClock(text, out _).Should().BeFalse();

    [Fact]
    public void A_range_ends_after_it_starts_and_by_midnight()
    {
        TimeOfDayRange.IsValid(540, 1020).Should().BeTrue();
        TimeOfDayRange.IsValid(1320, 1440).Should().BeTrue("a range may end at midnight");
        TimeOfDayRange.IsValid(540, 540).Should().BeFalse();
        TimeOfDayRange.IsValid(1020, 540).Should().BeFalse("a range never crosses midnight; that is two ranges");
        TimeOfDayRange.IsValid(-1, 60).Should().BeFalse();
        TimeOfDayRange.IsValid(0, 1441).Should().BeFalse();

        var create = () => new TimeOfDayRange(600, 540);
        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Ranges_print_as_clock_times()
    {
        Clock.Range("09:00-17:30").ToString().Should().Be("09:00-17:30");
        Clock.Range("22:00-24:00").ToString().Should().Be("22:00-24:00");
        Clock.Range("09:00-17:30").Minutes.Should().Be(510);
    }

    [Fact]
    public void Touching_ranges_do_not_overlap()
    {
        Clock.Range("09:00-12:00").Overlaps(Clock.Range("12:00-15:00")).Should().BeFalse();
        Clock.Range("09:00-12:00").Overlaps(Clock.Range("11:59-15:00")).Should().BeTrue();
        Clock.Range("09:00-17:00").Overlaps(Clock.Range("10:00-11:00")).Should().BeTrue();
    }

    [Fact]
    public void The_first_overlap_is_found_whatever_the_order()
    {
        TimeOfDayRange.FirstOverlap([Clock.Range("13:00-17:00"), Clock.Range("09:00-12:00"), Clock.Range("12:00-13:00")]).Should().BeNull();

        var overlap = TimeOfDayRange.FirstOverlap([Clock.Range("14:00-15:00"), Clock.Range("09:00-17:00")]);
        overlap.Should().Be((Clock.Range("09:00-17:00"), Clock.Range("14:00-15:00")));
    }
}
