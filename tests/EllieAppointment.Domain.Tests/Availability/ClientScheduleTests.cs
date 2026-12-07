using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class ClientScheduleTests
{
    private static readonly Guid _clientId = Guid.CreateVersion7();

    // Monday 7 December 2026, 10:00 in Manila.
    private static readonly DateTimeOffset _now = Clock.Utc("2026-12-07T02:00:00Z");
    private static readonly DateOnly _today = new(2026, 12, 7);

    private readonly Branch _makati = Owned(new Branch("Makati", "makati", _now));
    private readonly Branch _cebu = Owned(new Branch("Cebu", "cebu", _now));
    private readonly Staff _ana;

    public ClientScheduleTests() => _ana = Owned(new Staff(_makati.Id, "Ana", _now));

    [Fact]
    public void Opening_hours_are_replaced_as_a_whole()
    {
        var schedule = Schedule();
        schedule.SetOpeningHours(_makati.Id, Clock.Weekly(Clock.Weekdays, "09:00-17:00"), _now).Succeeded.Should().BeTrue();
        var saved = Reloaded(schedule);

        saved.SetOpeningHours(_makati.Id, Clock.Weekly([DayOfWeek.Saturday], "10:00-14:00"), _now).Succeeded.Should().BeTrue();

        saved.OpeningHours(_makati.Id).Ranges.Should().Equal(new WeeklyRange(DayOfWeek.Saturday, Clock.Range("10:00-14:00")));
        saved.Removed.Should().HaveCount(5).And.AllBeOfType<BranchHours>();
        saved.Added.Should().ContainSingle().Which.Should().BeOfType<BranchHours>().Which.ClientId.Should().Be(_clientId);
        saved.OpeningHours(_cebu.Id).IsEmpty.Should().BeTrue("each branch has its own hours");
    }

    [Fact]
    public void Two_branches_keep_their_own_hours_and_the_slot_engine_follows_them()
    {
        var schedule = Schedule();
        schedule.SetOpeningHours(_makati.Id, Clock.Weekly(Clock.Weekdays, "09:00-12:00"), _now);
        schedule.SetOpeningHours(_cebu.Id, Clock.Weekly(Clock.Weekdays, "13:00-15:00"), _now);
        var cebuStaff = Owned(new Staff(_cebu.Id, "Ben", _now));

        var makati = SlotsAt(schedule, _makati.Id, _ana.Id);
        var cebu = SlotsAt(new ClientSchedule(_clientId, "Asia/Manila", [_makati, _cebu], [cebuStaff], [.. schedule.Added.OfType<BranchHours>()], [], [], [], [], []), _cebu.Id, cebuStaff.Id);

        makati.Should().Equal("09:00", "09:30", "10:00", "10:30", "11:00");
        cebu.Should().Equal("13:00", "13:30", "14:00");
    }

    [Fact]
    public void Staff_work_whenever_the_branch_is_open_until_given_their_own_hours()
    {
        var schedule = Schedule();
        schedule.OwnHoursOf(_ana.Id).Should().BeNull();

        schedule.SetStaffHours(_ana.Id, Clock.Weekly([DayOfWeek.Tuesday], "09:00-12:00"), _now).Succeeded.Should().BeTrue();
        _ana.HasOwnHours.Should().BeTrue();
        schedule.OwnHoursOf(_ana.Id)!.On(DayOfWeek.Tuesday).Should().Equal(Clock.Range("09:00-12:00"));
        var saved = Reloaded(schedule);

        saved.SetStaffHours(_ana.Id, null, _now).Succeeded.Should().BeTrue();
        _ana.HasOwnHours.Should().BeFalse();
        saved.OwnHoursOf(_ana.Id).Should().BeNull();
        saved.Removed.Should().ContainSingle().Which.Should().BeOfType<StaffHours>();
    }

    [Fact]
    public void Own_hours_need_at_least_one_range()
    {
        var schedule = Schedule();

        schedule.SetStaffHours(_ana.Id, WeeklyHours.None, _now).Error.Should().Contain("at least one time range");
        _ana.HasOwnHours.Should().BeFalse();
    }

    [Fact]
    public void Rules_are_set_per_branch_and_checked()
    {
        var schedule = Schedule();
        var rules = new AppointmentRules(MinimumNoticeMinutes: 30, CancellationCutoffHours: 12, MaxDaysAhead: 90, SlotIntervalMinutes: 15);

        schedule.SetRules(_makati.Id, rules).Succeeded.Should().BeTrue();
        schedule.SetRules(_cebu.Id, rules with { SlotIntervalMinutes = 7 }).Error.Should().Contain("slot interval");

        _makati.Rules.Should().Be(rules);
        _cebu.Rules.Should().Be(AppointmentRules.Default);
    }

    [Fact]
    public void A_new_branch_has_the_default_rules_and_refuses_invalid_ones()
    {
        var branch = new Branch("Taguig", "taguig", _now);

        var set = () => branch.SetRules(AppointmentRules.Default with { SlotIntervalMinutes = 7 });

        branch.Rules.Should().Be(AppointmentRules.Default);
        set.Should().Throw<ArgumentException>();
        branch.Rules.Should().Be(AppointmentRules.Default);
    }

    [Fact]
    public void Several_branches_can_be_closed_at_once()
    {
        var schedule = Schedule();

        var closed = schedule.CloseBranches([_makati.Id, _cebu.Id], new DateRange(_today.AddDays(18), _today.AddDays(19)), " Christmas ", _now);

        closed.Value.Should().HaveCount(2);
        closed.Value!.Select(closure => closure.BranchId).Should().BeEquivalentTo([_makati.Id, _cebu.Id]);
        closed.Value!.Should().OnlyContain(closure => closure.Reason == "Christmas" && closure.FirstDate == new DateOnly(2026, 12, 25) && closure.ClientId == _clientId);
        schedule.CalendarOf(_cebu.Id).HoursOn(new DateOnly(2026, 12, 25)).Should().BeEmpty();
    }

    [Fact]
    public void Closures_start_today_or_later_and_have_limits()
    {
        var schedule = Schedule();

        schedule.CloseBranches([_makati.Id], new DateRange(_today.AddDays(-1), _today), null, _now).Error.Should().Contain("from today on");
        schedule.CloseBranches([_makati.Id], new DateRange(_today, _today.AddDays(400)), null, _now).Error.Should().Contain("at most 366 days");
        schedule.CloseBranches([], new DateRange(_today, _today), null, _now).Error.Should().Contain("at least one branch");
        schedule.CloseBranches([Guid.NewGuid()], new DateRange(_today, _today), null, _now).Error.Should().Contain("no longer exists");
        schedule.CloseBranches([_makati.Id], new DateRange(_today, _today), new string('x', 201), _now).Error.Should().Contain("reason");
        schedule.Added.Should().BeEmpty();

        schedule.CloseBranches([_makati.Id], new DateRange(_today, _today), null, _now).Succeeded.Should().BeTrue("today itself can be closed");
    }

    [Fact]
    public void A_closure_can_be_removed()
    {
        var schedule = Schedule();
        var closure = schedule.CloseBranches([_makati.Id], new DateRange(_today, _today), null, _now).Value!.Single();
        var saved = Reloaded(schedule);

        saved.RemoveClosure(closure.Id).Succeeded.Should().BeTrue();
        saved.ClosuresOf(_makati.Id).Should().BeEmpty();
        saved.Removed.Should().Equal(closure);
        saved.RemoveClosure(closure.Id).Error.Should().Contain("no longer exists");
    }

    [Fact]
    public void Special_hours_replace_one_date_and_an_empty_list_removes_them()
    {
        var schedule = Schedule();
        var date = _today.AddDays(16);

        schedule.SetSpecialHours(_makati.Id, date, [Clock.Range("13:00-17:00"), Clock.Range("09:00-12:00")], _now).Succeeded.Should().BeTrue();
        schedule.SpecialHoursOf(_makati.Id)[date].Should().Equal(Clock.Range("09:00-12:00"), Clock.Range("13:00-17:00"));

        schedule.SetSpecialHours(_makati.Id, date, [Clock.Range("10:00-20:00")], _now).Succeeded.Should().BeTrue();
        schedule.SpecialHoursOf(_makati.Id)[date].Should().Equal(Clock.Range("10:00-20:00"));

        schedule.SetSpecialHours(_makati.Id, date, [], _now).Succeeded.Should().BeTrue();
        schedule.SpecialHoursOf(_makati.Id).Should().BeEmpty();
        schedule.Added.Should().BeEmpty("rows added and removed in one change are never saved");
        schedule.Removed.Should().BeEmpty();
    }

    [Fact]
    public void Special_hours_must_not_overlap_or_be_in_the_past()
    {
        var schedule = Schedule();

        schedule.SetSpecialHours(_makati.Id, _today, [Clock.Range("09:00-12:00"), Clock.Range("11:00-13:00")], _now).Error.Should().Contain("overlap");
        schedule.SetSpecialHours(_makati.Id, _today.AddDays(-1), [Clock.Range("09:00-12:00")], _now).Error.Should().Contain("from today on");
    }

    [Fact]
    public void Blocked_time_is_given_on_the_clients_clock_and_kept_in_UTC()
    {
        var schedule = Schedule();
        var tuesday = _today.AddDays(1);

        var blocked = schedule.BlockTime(_makati.Id, Clock.Local(tuesday, "13:00"), Clock.Local(tuesday, "14:30"), "Staff meeting", _now);

        blocked.Value!.StartUtc.Should().Be(Clock.Utc("2026-12-08T05:00:00Z"));
        blocked.Value.EndUtc.Should().Be(Clock.Utc("2026-12-08T06:30:00Z"));
        blocked.Value.Reason.Should().Be("Staff meeting");
        schedule.BlockedTimesOf(_makati.Id).Should().Equal(blocked.Value);
        schedule.CalendarOf(_makati.Id).BlockedTimes.Should().Equal(blocked.Value.Time);
    }

    [Fact]
    public void Blocked_time_and_time_off_must_end_after_they_start_and_not_be_over()
    {
        var schedule = Schedule();

        schedule.BlockTime(_makati.Id, Clock.Local(_today, "15:00"), Clock.Local(_today, "14:00"), null, _now).Error.Should().Contain("end must be after the start");
        schedule.BlockTime(_makati.Id, Clock.Local(_today, "08:00"), Clock.Local(_today, "09:00"), null, _now).Error.Should().Contain("already over");
        schedule.AddTimeOff(_ana.Id, Clock.Local(_today, "09:00"), Clock.Local(_today.AddDays(400), "09:00"), null, _now).Error.Should().Contain("at most 366 days");
        schedule.AddTimeOff(Guid.NewGuid(), Clock.Local(_today, "12:00"), Clock.Local(_today, "13:00"), null, _now).Error.Should().Contain("no longer exists");

        schedule.BlockTime(_makati.Id, Clock.Local(_today, "08:00"), Clock.Local(_today, "11:00"), null, _now).Succeeded.Should().BeTrue("it is not over yet at 10:00");
    }

    [Fact]
    public void Time_off_belongs_to_the_staff_member_and_reaches_the_slot_engine()
    {
        var schedule = Schedule();
        var tuesday = _today.AddDays(1);
        var timeOff = schedule.AddTimeOff(_ana.Id, Clock.Local(tuesday, "00:00"), Clock.Local(tuesday.AddDays(3), "00:00"), "Vacation", _now).Value!;
        var saved = Reloaded(schedule);

        saved.TimeOffOf(_ana.Id).Should().Equal(timeOff);
        saved.CalendarOfStaff(_ana.Id, []).TimeOff.Should().Equal(timeOff.Time);

        saved.RemoveTimeOff(timeOff.Id).Succeeded.Should().BeTrue();
        saved.TimeOffOf(_ana.Id).Should().BeEmpty();
        saved.Removed.Should().Equal(timeOff);
    }

    [Fact]
    public void Everything_must_belong_to_the_client()
    {
        var foreign = new Branch("Elsewhere", "elsewhere", _now);
        foreign.AssignToClient(Guid.CreateVersion7());

        var create = () => new ClientSchedule(_clientId, "Asia/Manila", [_makati, foreign], [], [], [], [], [], [], []);

        create.Should().Throw<ArgumentException>();
    }

    private static List<string> SlotsAt(ClientSchedule schedule, Guid branchId, Guid staffId) =>
        SlotCalculator.Find(new SlotSearch(
                schedule.Zone,
                _now,
                AppointmentRules.Default,
                new ServiceTiming(60, 0, 0),
                schedule.CalendarOf(branchId),
                [schedule.CalendarOfStaff(staffId, [])],
                _today.AddDays(1),
                _today.AddDays(1)))
            .Select(slot => slot.LocalStart.ToString("HH:mm"))
            .ToList();

    private ClientSchedule Schedule() => new(_clientId, "Asia/Manila", [_makati, _cebu], [_ana], [], [], [], [], [], []);

    /// <summary>The schedule as the store would load it after saving <paramref name="changed"/>.</summary>
    private ClientSchedule Reloaded(ClientSchedule changed) =>
        new(
            _clientId,
            "Asia/Manila",
            [_makati, _cebu],
            [_ana],
            changed.Added.OfType<BranchHours>(),
            changed.Added.OfType<StaffHours>(),
            changed.Added.OfType<SpecialHours>(),
            changed.Added.OfType<BranchClosure>(),
            changed.Added.OfType<BranchBlockedTime>(),
            changed.Added.OfType<StaffTimeOff>());

    private static T Owned<T>(T entity)
        where T : ClientOwnedEntity
    {
        entity.AssignToClient(_clientId);
        return entity;
    }
}
