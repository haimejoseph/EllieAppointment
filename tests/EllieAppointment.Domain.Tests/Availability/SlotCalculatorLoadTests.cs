using System.Diagnostics;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

/// <summary>
/// The slot engine with far more work than a real page asks for: a public page asks for one month and a branch has
/// a few staff. The limits are loose so a slow test machine passes; the times are written to the test output.
/// </summary>
public sealed class SlotCalculatorLoadTests
{
    private static readonly DateOnly _first = new(2026, 12, 7);
    private static readonly DateTimeOffset _now = Clock.At(Clock.Manila, _first, "06:00");

    [Fact]
    public void A_year_of_five_minute_starts_for_25_busy_staff_takes_well_under_a_few_seconds()
    {
        var last = _first.AddDays(AppointmentRules.MaxBookingDays - 1);
        var search = Search(staffCount: 25, _first, last, slotInterval: 5);
        SlotCalculator.Find(Search(staffCount: 2, _first, _first.AddDays(6), slotInterval: 30));

        var timer = Stopwatch.StartNew();
        var slots = SlotCalculator.Find(search);
        timer.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine($"{slots.Count} slots for 25 staff over {AppointmentRules.MaxBookingDays} days in {timer.ElapsedMilliseconds} ms");
        slots.Should().NotBeEmpty();
        timer.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void A_month_page_for_a_typical_branch_takes_a_few_milliseconds_even_when_repeated()
    {
        var search = Search(staffCount: 5, _first, _first.AddDays(30), slotInterval: 30);
        SlotCalculator.Find(search);

        var timer = Stopwatch.StartNew();
        for (var request = 0; request < 200; request++)
        {
            SlotCalculator.Find(search);
        }

        timer.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine($"200 month pages for 5 staff in {timer.ElapsedMilliseconds} ms");
        timer.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// A branch open every day 07:00-22:00 with "Any available" over <paramref name="staffCount"/> staff, each with
    /// eight 45-minute appointments (and 10-minute buffers) a day and some time off.
    /// </summary>
    private static SlotSearch Search(int staffCount, DateOnly from, DateOnly to, int slotInterval)
    {
        var staff = new List<StaffCalendar>();
        for (var member = 0; member < staffCount; member++)
        {
            var busy = new List<InstantRange>();
            var timeOff = new List<InstantRange>();
            for (var date = from; date <= to; date = date.AddDays(1))
            {
                for (var appointment = 0; appointment < 8; appointment++)
                {
                    var start = LocalTimes.ToUtc(Clock.Manila, date, (7 * 60) + (((member * 15) + (appointment * 105)) % (14 * 60)));
                    busy.Add(new InstantRange(start, start.AddMinutes(65)));
                }

                if ((date.DayNumber + member) % 9 == 0)
                {
                    timeOff.Add(Clock.During(Clock.Manila, date, "12:00-15:00"));
                }
            }

            staff.Add(new StaffCalendar(Guid.CreateVersion7(), member % 3 == 0 ? Clock.Weekly(Clock.Weekdays, "08:00-18:00") : null, timeOff, busy));
        }

        return new SlotSearch(
            Clock.Manila,
            _now,
            AppointmentRules.Default with { SlotIntervalMinutes = slotInterval, MaxDaysAhead = AppointmentRules.MaxBookingDays },
            new ServiceTiming(45, 5, 10),
            new BranchCalendar(Clock.Weekly(Clock.EveryDay, "07:00-22:00"), new Dictionary<DateOnly, IReadOnlyList<TimeOfDayRange>>(), [], []),
            staff,
            from,
            to);
    }
}
