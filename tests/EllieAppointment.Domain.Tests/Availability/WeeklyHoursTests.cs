using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class WeeklyHoursTests
{
    [Fact]
    public void Ranges_are_sorted_Monday_first_then_by_start()
    {
        var hours = WeeklyHours.Create(
        [
            new WeeklyRange(DayOfWeek.Sunday, Clock.Range("10:00-14:00")),
            new WeeklyRange(DayOfWeek.Monday, Clock.Range("13:00-17:00")),
            new WeeklyRange(DayOfWeek.Monday, Clock.Range("09:00-12:00")),
        ]).Value!;

        hours.Ranges.Select(range => $"{range.Day} {range.Time}").Should().Equal("Monday 09:00-12:00", "Monday 13:00-17:00", "Sunday 10:00-14:00");
        hours.On(DayOfWeek.Monday).Should().Equal(Clock.Range("09:00-12:00"), Clock.Range("13:00-17:00"));
        hours.On(DayOfWeek.Tuesday).Should().BeEmpty();
    }

    [Fact]
    public void Ranges_of_one_day_may_touch_but_not_overlap()
    {
        WeeklyHours.Create([new(DayOfWeek.Monday, Clock.Range("09:00-12:00")), new(DayOfWeek.Monday, Clock.Range("12:00-15:00"))]).Succeeded.Should().BeTrue();
        WeeklyHours.Create([new(DayOfWeek.Monday, Clock.Range("09:00-12:00")), new(DayOfWeek.Tuesday, Clock.Range("10:00-15:00"))]).Succeeded.Should().BeTrue();

        WeeklyHours.Create([new(DayOfWeek.Monday, Clock.Range("09:00-12:00")), new(DayOfWeek.Monday, Clock.Range("11:00-15:00"))])
            .Error.Should().Be("On Monday, 09:00-12:00 and 11:00-15:00 overlap.");
    }

    [Fact]
    public void A_day_has_a_limited_number_of_ranges()
    {
        var ranges = Enumerable.Range(0, WeeklyHours.MaxRangesPerDay + 1).Select(hour => new WeeklyRange(DayOfWeek.Friday, new TimeOfDayRange(hour * 60, (hour * 60) + 30)));

        WeeklyHours.Create(ranges).Error.Should().Contain("Friday has more than");
    }

    [Fact]
    public void No_ranges_is_closed_every_day()
    {
        WeeklyHours.None.IsEmpty.Should().BeTrue();
        WeeklyHours.Create([]).Value!.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, 0)]
    [InlineData(DayOfWeek.Saturday, 5)]
    [InlineData(DayOfWeek.Sunday, 6)]
    public void Days_are_numbered_from_Monday(DayOfWeek day, int index) => WeeklyHours.DayIndex(day).Should().Be(index);
}
