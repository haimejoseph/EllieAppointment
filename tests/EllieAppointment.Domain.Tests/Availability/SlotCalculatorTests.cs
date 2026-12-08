using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

/// <summary>
/// The slot engine, scenario by scenario. Unless a test says otherwise: a Manila branch open on weekdays 09:00-17:00,
/// one staff member (Ana) who works whenever it is open, a 60-minute service without buffers, 30-minute slots, and
/// "now" is Monday 7 December 2026 at 08:00, so the default 2-hour notice only matters for Monday.
/// </summary>
public sealed class SlotCalculatorTests
{
    private static readonly DateOnly _monday = new(2026, 12, 7);
    private static readonly DateOnly _tuesday = _monday.AddDays(1);
    private static readonly DateOnly _wednesday = _monday.AddDays(2);
    private static readonly Guid _ana = Guid.Parse("0190a000-0000-7000-8000-00000000000a");
    private static readonly Guid _ben = Guid.Parse("0190a000-0000-7000-8000-00000000000b");

    private TimeZoneInfo _zone = Clock.Manila;
    private DateTimeOffset _now = Clock.At(Clock.Manila, _monday, "08:00");
    private AppointmentRules _rules = AppointmentRules.Default;
    private ServiceTiming _service = new(60, 0, 0);
    private WeeklyHours _branchHours = Clock.Weekly(Clock.Weekdays, "09:00-17:00");
    private readonly Dictionary<DateOnly, IReadOnlyList<TimeOfDayRange>> _specialHours = [];
    private readonly List<DateRange> _closures = [];
    private readonly List<InstantRange> _branchBlocks = [];
    private readonly Dictionary<Guid, StaffSetup> _staff = new() { [_ana] = new() };

    [Fact]
    public void A_normal_day_offers_every_start_that_fits_before_closing()
    {
        StartsOn(_tuesday).Should().Equal(Clock.Every(30, "09:00", "16:00"));

        var first = Find(_tuesday, _tuesday)[0];
        first.Start.Should().Be(Clock.Utc("2026-12-08T01:00:00Z"));
        first.End.Should().Be(Clock.Utc("2026-12-08T02:00:00Z"));
        first.LocalStart.Should().Be(new DateTime(2026, 12, 8, 9, 0, 0));
        first.StaffIds.Should().Equal(_ana);
    }

    [Fact]
    public void A_split_shift_offers_nothing_that_runs_into_the_break()
    {
        _branchHours = Clock.Weekly(Clock.Weekdays, "09:00-12:00", "13:00-17:00");

        StartsOn(_tuesday).Should().Equal([.. Clock.Every(30, "09:00", "11:00"), .. Clock.Every(30, "13:00", "16:00")]);
    }

    [Fact]
    public void A_day_without_hours_offers_nothing()
    {
        var saturday = _monday.AddDays(5);

        StartsOn(saturday).Should().BeEmpty();
        StartsOn(saturday.AddDays(1)).Should().BeEmpty();
    }

    [Fact]
    public void A_closed_day_offers_nothing_and_the_next_day_is_normal()
    {
        _closures.Add(new DateRange(_tuesday, _tuesday));

        StartsOn(_tuesday).Should().BeEmpty();
        StartsOn(_wednesday).Should().Equal(Clock.Every(30, "09:00", "16:00"));
    }

    [Fact]
    public void Special_hours_replace_the_weekly_hours_on_their_date()
    {
        var saturday = _monday.AddDays(5);
        _specialHours[_tuesday] = [Clock.Range("10:00-14:00")];
        _specialHours[saturday] = [Clock.Range("09:00-12:00")];

        StartsOn(_tuesday).Should().Equal(Clock.Every(30, "10:00", "13:00"));
        StartsOn(saturday).Should().Equal(Clock.Every(30, "09:00", "11:00"), "special hours can open a day that is usually closed");
        StartsOn(_wednesday).Should().Equal(Clock.Every(30, "09:00", "16:00"));
    }

    [Fact]
    public void A_closure_wins_over_special_hours()
    {
        _specialHours[_tuesday] = [Clock.Range("10:00-14:00")];
        _closures.Add(new DateRange(_monday, _wednesday));

        StartsOn(_tuesday).Should().BeEmpty();
    }

    [Fact]
    public void Time_blocked_for_the_whole_branch_is_skipped_by_every_appointment()
    {
        _branchBlocks.Add(Clock.During(_zone, _tuesday, "12:00-13:00"));

        StartsOn(_tuesday).Should().Equal([.. Clock.Every(30, "09:00", "11:00"), .. Clock.Every(30, "13:00", "16:00")]);
    }

    [Fact]
    public void Part_day_time_off_removes_only_that_staff_members_time()
    {
        _staff[_ana] = new() { TimeOff = [Clock.During(_zone, _tuesday, "14:00-17:00")] };

        StartsOn(_tuesday).Should().Equal(Clock.Every(30, "09:00", "13:00"));
        StartsOn(_wednesday).Should().Equal(Clock.Every(30, "09:00", "16:00"));
    }

    [Fact]
    public void Time_off_over_several_days_removes_all_of_them()
    {
        _staff[_ana] = new() { TimeOff = [new InstantRange(Clock.At(_zone, _tuesday, "00:00"), Clock.At(_zone, _wednesday.AddDays(1), "00:00"))] };

        StartsOn(_tuesday).Should().BeEmpty();
        StartsOn(_wednesday).Should().BeEmpty();
        StartsOn(_wednesday.AddDays(1)).Should().Equal(Clock.Every(30, "09:00", "16:00"));
    }

    [Fact]
    public void A_staff_member_is_only_available_when_both_their_hours_and_the_branch_allow()
    {
        _staff[_ana] = new() { OwnHours = Clock.Weekly(Clock.EveryDay, "07:00-12:00") };

        StartsOn(_tuesday).Should().Equal(Clock.Every(30, "09:00", "11:00"), "the branch opens at 09:00");
        StartsOn(_monday.AddDays(5)).Should().BeEmpty("the branch is closed on Saturday, whatever their own hours say");
    }

    [Fact]
    public void A_staff_member_with_their_own_split_hours_works_only_in_them()
    {
        _staff[_ana] = new() { OwnHours = Clock.Weekly([DayOfWeek.Tuesday], "09:00-11:00", "15:00-17:00") };

        StartsOn(_tuesday).Should().Equal([.. Clock.Every(30, "09:00", "10:00"), .. Clock.Every(30, "15:00", "16:00")]);
        StartsOn(_wednesday).Should().BeEmpty("they do not work Wednesdays");
    }

    [Fact]
    public void Two_branches_with_different_hours_offer_different_times()
    {
        var makati = StartsOn(_tuesday);
        _branchHours = Clock.Weekly(Clock.Weekdays, "12:00-20:00");
        var cebu = StartsOn(_tuesday);

        makati.Should().Equal(Clock.Every(30, "09:00", "16:00"));
        cebu.Should().Equal(Clock.Every(30, "12:00", "19:00"));
    }

    [Fact]
    public void A_service_longer_than_a_gap_does_not_fit_in_it()
    {
        _branchHours = Clock.Weekly(Clock.Weekdays, "09:00-10:00", "10:30-12:00");
        _service = new ServiceTiming(90, 0, 0);

        StartsOn(_tuesday).Should().Equal("10:30");
    }

    [Fact]
    public void Buffers_are_working_time_inside_the_hours()
    {
        _branchHours = Clock.Weekly(Clock.Weekdays, "09:00-12:00");
        _service = new ServiceTiming(60, BufferBeforeMinutes: 15, BufferAfterMinutes: 15);

        StartsOn(_tuesday).Should().Equal("09:30", "10:00", "10:30");
    }

    [Fact]
    public void Slot_ends_exclude_the_buffers()
    {
        _service = new ServiceTiming(45, 10, 20);

        var slot = Find(_tuesday, _tuesday)[0];

        (slot.End - slot.Start).Should().Be(TimeSpan.FromMinutes(45));
    }

    [Fact]
    public void Buffers_never_overlap_an_existing_appointment()
    {
        _service = new ServiceTiming(30, BufferBeforeMinutes: 15, BufferAfterMinutes: 15);
        _staff[_ana] = new() { Busy = [Clock.During(_zone, _tuesday, "11:00-12:00")] };

        StartsOn(_tuesday).Should().Equal([.. Clock.Every(30, "09:30", "10:00"), .. Clock.Every(30, "12:30", "16:00")]);
    }

    [Fact]
    public void An_existing_appointment_blocks_only_its_own_staff_member()
    {
        _staff[_ana] = new() { Busy = [Clock.During(_zone, _tuesday, "09:00-17:00")] };
        _staff[_ben] = new();

        Find(_tuesday, _tuesday).Should().OnlyContain(slot => slot.StaffIds.SequenceEqual(new[] { _ben }));
    }

    [Fact]
    public void Nothing_starts_sooner_than_the_minimum_notice()
    {
        _now = Clock.At(_zone, _monday, "10:10");

        StartsOn(_monday).Should().Equal(Clock.Every(30, "12:30", "16:00"));
    }

    [Fact]
    public void A_start_exactly_at_the_minimum_notice_is_offered()
    {
        _now = Clock.At(_zone, _monday, "10:00");

        StartsOn(_monday).Should().StartWith("12:00");
    }

    [Fact]
    public void A_shorter_notice_offers_more_of_today()
    {
        _now = Clock.At(_zone, _monday, "10:10");
        _rules = _rules with { MinimumNoticeMinutes = 0 };

        StartsOn(_monday).Should().StartWith("10:30");
    }

    [Fact]
    public void Dates_beyond_the_days_ahead_limit_and_in_the_past_offer_nothing()
    {
        _branchHours = Clock.Weekly(Clock.EveryDay, "09:00-17:00");
        _rules = _rules with { MaxDaysAhead = 10 };

        var slots = Find(_monday.AddDays(-3), _monday.AddDays(20));

        var dates = slots.Select(slot => DateOnly.FromDateTime(slot.LocalStart)).Distinct().ToList();
        dates.Should().StartWith(_monday).And.EndWith(_monday.AddDays(10)).And.HaveCount(11);
    }

    [Fact]
    public void The_last_day_ahead_counts_from_today_in_the_clients_zone()
    {
        // 23:30 UTC on Sunday is already Monday in Manila.
        _now = Clock.Utc("2026-12-06T23:30:00Z");
        _rules = _rules with { MaxDaysAhead = 1 };

        StartsOn(_tuesday).Should().NotBeEmpty();
        StartsOn(_wednesday).Should().BeEmpty();
    }

    [Theory]
    [InlineData(15, "16:00", 29)]
    [InlineData(45, "15:45", 10)]
    [InlineData(60, "16:00", 8)]
    public void Start_times_step_by_the_slot_interval_from_midnight(int interval, string last, int count)
    {
        _rules = _rules with { SlotIntervalMinutes = interval };

        var starts = StartsOn(_tuesday);

        starts.Should().HaveCount(count).And.StartWith("09:00").And.EndWith(last);
        starts.Should().Equal(Clock.Every(interval, "09:00", last));
    }

    [Fact]
    public void Starts_follow_the_grid_even_when_the_hours_do_not()
    {
        _branchHours = Clock.Weekly(Clock.Weekdays, "09:15-12:00");

        StartsOn(_tuesday).Should().Equal("09:30", "10:00", "10:30", "11:00");
    }

    [Fact]
    public void Any_available_offers_a_slot_when_at_least_one_qualified_person_is_free()
    {
        _staff[_ana] = new() { Busy = [Clock.During(_zone, _tuesday, "09:00-12:00")] };
        _staff[_ben] = new() { TimeOff = [Clock.During(_zone, _tuesday, "14:00-17:00")] };

        var slots = Find(_tuesday, _tuesday).ToDictionary(slot => slot.LocalStart.ToString("HH:mm"), slot => slot.StaffIds);

        slots.Keys.Should().Equal(Clock.Every(30, "09:00", "16:00"));
        slots["09:00"].Should().Equal(_ben);
        slots["12:00"].Should().BeEquivalentTo([_ana, _ben]);
        slots["16:00"].Should().Equal(_ana);
    }

    [Fact]
    public void Any_available_offers_nothing_when_nobody_is_free()
    {
        _staff[_ana] = new() { Busy = [Clock.During(_zone, _tuesday, "09:00-13:00")] };
        _staff[_ben] = new() { Busy = [Clock.During(_zone, _tuesday, "12:00-17:00")] };

        StartsOn(_tuesday).Should().Equal([.. Clock.Every(30, "09:00", "11:00"), .. Clock.Every(30, "13:00", "16:00")]);
    }

    [Fact]
    public void No_staff_means_no_slots()
    {
        _staff.Clear();

        StartsOn(_tuesday).Should().BeEmpty();
    }

    [Fact]
    public void An_appointment_can_run_across_midnight_when_the_hours_do()
    {
        _branchHours = WeeklyHours.From([new(DayOfWeek.Tuesday, Clock.Range("20:00-24:00")), new(DayOfWeek.Wednesday, Clock.Range("00:00-02:00"))]);
        _service = new ServiceTiming(120, 0, 0);

        StartsOn(_tuesday).Should().Equal(Clock.Every(30, "20:00", "23:30"));
        StartsOn(_wednesday).Should().Equal("00:00");
    }

    [Fact]
    public void Slots_belong_to_the_local_date_even_when_UTC_is_still_the_day_before()
    {
        _branchHours = Clock.Weekly(Clock.Weekdays, "07:00-09:00");

        var first = Find(_tuesday, _tuesday)[0];

        first.LocalStart.Should().Be(new DateTime(2026, 12, 8, 7, 0, 0));
        first.Start.Should().Be(Clock.Utc("2026-12-07T23:00:00Z"));
    }

    [Fact]
    public void Daylight_saving_keeps_opening_hours_on_the_local_clock()
    {
        var springForward = new DateOnly(2026, 3, 8);
        _zone = Clock.NewYork;
        _now = Clock.At(_zone, springForward.AddDays(-7), "08:00");
        _branchHours = Clock.Weekly(Clock.EveryDay, "09:00-17:00");

        Find(springForward.AddDays(-1), springForward.AddDays(-1))[0].Start.Should().Be(Clock.Utc("2026-03-07T14:00:00Z"));
        Find(springForward, springForward)[0].Start.Should().Be(Clock.Utc("2026-03-08T13:00:00Z"));
        StartsOn(springForward).Should().Equal(Clock.Every(30, "09:00", "16:00"));
    }

    [Fact]
    public void The_hour_the_clock_skips_is_never_offered()
    {
        var springForward = new DateOnly(2026, 3, 8);
        _zone = Clock.NewYork;
        _now = Clock.At(_zone, springForward.AddDays(-7), "08:00");
        _branchHours = Clock.Weekly([DayOfWeek.Sunday], "01:00-04:00");
        _service = new ServiceTiming(30, 0, 0);

        var slots = Find(springForward, springForward);

        slots.Select(slot => slot.LocalStart.ToString("HH:mm")).Should().Equal("01:00", "01:30", "03:00", "03:30");
        slots.Select(slot => slot.Start).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void The_hour_the_clock_repeats_is_offered_once()
    {
        var fallBack = new DateOnly(2026, 11, 1);
        _zone = Clock.NewYork;
        _now = Clock.At(_zone, fallBack.AddDays(-7), "08:00");
        _branchHours = Clock.Weekly([DayOfWeek.Sunday], "00:00-03:00");

        var slots = Find(fallBack, fallBack);

        slots.Select(slot => slot.LocalStart.ToString("HH:mm")).Should().Equal("00:00", "00:30", "01:00", "01:30", "02:00");
        slots.Select(slot => slot.Start).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Slots_come_in_time_order_across_several_days()
    {
        var slots = Find(_tuesday, _wednesday.AddDays(7));

        slots.Select(slot => slot.Start).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        slots.Should().HaveCount(15 * 7, "seven weekdays");
    }

    /// <summary>
    /// Property-style: random hours, buffers, appointments, and time off. Whatever the mix, no slot lets a listed staff
    /// member overlap one of their appointments or time off (buffers included), and every slot respects the hours.
    /// </summary>
    [Fact]
    public void No_slot_ever_overlaps_the_staff_members_appointments_or_time_off()
    {
        var random = new Random(20261207);
        var checkedSlots = 0;
        for (var round = 0; round < 300; round++)
        {
            var scenario = new SlotCalculatorTests
            {
                _rules = AppointmentRules.Default with
                {
                    MinimumNoticeMinutes = random.Next(0, 240),
                    SlotIntervalMinutes = AppointmentRules.SlotIntervals[random.Next(AppointmentRules.SlotIntervals.Count)],
                },
                _service = new ServiceTiming(random.Next(1, 13) * 10, random.Next(0, 4) * 5, random.Next(0, 4) * 10),
                _branchHours = Clock.Weekly(Clock.Weekdays, $"{random.Next(6, 10):00}:00-12:00", $"13:00-{random.Next(15, 22):00}:30"),
            };
            scenario._staff.Clear();
            foreach (var staffId in new[] { _ana, _ben })
            {
                scenario._staff[staffId] = new() { Busy = RandomRanges(random, 6), TimeOff = RandomRanges(random, 2) };
            }

            foreach (var slot in scenario.Find(_monday, _monday.AddDays(4)))
            {
                checkedSlots++;
                var needed = new InstantRange(slot.Start.AddMinutes(-scenario._service.BufferBeforeMinutes), slot.End.AddMinutes(scenario._service.BufferAfterMinutes));
                slot.Start.Should().BeOnOrAfter(scenario._now.AddMinutes(scenario._rules.MinimumNoticeMinutes));
                scenario._branchHours.On(slot.LocalStart.DayOfWeek)
                    .Select(time => LocalTimes.ToUtc(Clock.Manila, DateOnly.FromDateTime(slot.LocalStart), time))
                    .Should().Contain(open => open.Contains(needed), $"round {round}: the slot at {slot.LocalStart} must be inside the hours");

                foreach (var staffId in slot.StaffIds)
                {
                    var setup = scenario._staff[staffId];
                    setup.Busy.Concat(setup.TimeOff).Should().NotContain(taken => taken.Overlaps(needed), $"round {round}: {slot.LocalStart} must not overlap");
                }
            }
        }

        checkedSlots.Should().BeGreaterThan(10_000, "the random scenarios must leave plenty of slots to check");
    }

    private static List<InstantRange> RandomRanges(Random random, int count) =>
        Enumerable.Range(0, count)
            .Select(_ =>
            {
                var start = Clock.At(Clock.Manila, _monday.AddDays(random.Next(0, 5)), "06:00").AddMinutes(random.Next(0, 16 * 12) * 5);
                return new InstantRange(start, start.AddMinutes(random.Next(1, 24) * 5));
            })
            .ToList();

    [Fact]
    public void An_exact_start_ignores_the_customer_rules_but_not_the_working_time()
    {
        _now = Clock.At(_zone, _tuesday, "10:30");
        _service = new ServiceTiming(60, 0, 15);

        FreeAt(_tuesday, "10:07").Should().Equal([_ana], "a walk-in can start between slot steps, earlier today, without notice");
        FreeAt(_tuesday.AddDays(42 * 7), "10:00").Should().Equal([_ana], "the days-ahead rule is for customers");
        FreeAt(_tuesday, "08:30").Should().BeEmpty("the branch opens at 09:00");
        FreeAt(_tuesday, "15:50").Should().BeEmpty("the buffer after would run past closing");
        FreeAt(_monday.AddDays(5), "10:00").Should().BeEmpty("Saturday has no hours");
    }

    [Fact]
    public void An_exact_start_misses_appointments_time_off_and_blocked_time()
    {
        _staff[_ben] = new() { Busy = [Clock.During(_zone, _tuesday, "10:00-11:00")] };
        _staff[_ana].TimeOff.Add(Clock.During(_zone, _tuesday, "13:00-14:00"));
        _branchBlocks.Add(Clock.During(_zone, _tuesday, "15:00-16:00"));

        FreeAt(_tuesday, "10:30").Should().Equal([_ana]);
        FreeAt(_tuesday, "11:00").Should().BeEquivalentTo([_ana, _ben]);
        FreeAt(_tuesday, "13:30").Should().Equal([_ben]);
        FreeAt(_tuesday, "14:30").Should().BeEmpty("the hour would run into the blocked time");
    }

    private IReadOnlyList<Guid> FreeAt(DateOnly date, string time) =>
        SlotCalculator.FreeStaffAt(Search(date, date), Clock.At(_zone, date, time));

    private List<string> StartsOn(DateOnly date) => Find(date, date).Select(slot => slot.LocalStart.ToString("HH:mm")).ToList();

    private IReadOnlyList<AvailableSlot> Find(DateOnly from, DateOnly to) => SlotCalculator.Find(Search(from, to));

    private SlotSearch Search(DateOnly from, DateOnly to) =>
        new(
            _zone,
            _now,
            _rules,
            _service,
            new BranchCalendar(_branchHours, _specialHours, _closures, _branchBlocks),
            _staff.Select(staff => new StaffCalendar(staff.Key, staff.Value.OwnHours, staff.Value.TimeOff, staff.Value.Busy)).ToList(),
            from,
            to);

    private sealed class StaffSetup
    {
        public WeeklyHours? OwnHours { get; init; }

        public List<InstantRange> TimeOff { get; init; } = [];

        public List<InstantRange> Busy { get; init; } = [];
    }
}
