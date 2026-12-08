using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>
/// The admin's appointments over in-memory stores: Makati is open 09:00-17:00 on weekdays, Cebu 13:00-17:00. Ana
/// (Makati) and Ben (Cebu) do Haircut (an hour); Cara (Makati) does only color. Now is Monday 7 December 2026, 10:00
/// in Manila. Mark manages Makati.
/// </summary>
public sealed class AppointmentsHandlerTests : IAsyncLifetime
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_walk_in_is_confirmed_at_once_and_the_customer_gets_the_private_link()
    {
        var booked = await BookAsync(Local(ScheduleTestSetup.Today, 10, 7));

        booked.Succeeded.Should().BeTrue(booked.Error);
        var appointment = _setup.Appointments.Appointments.Should().ContainSingle().Subject;
        appointment.Id.Should().Be(booked.Value);
        appointment.Status.Should().Be(AppointmentStatus.Confirmed);
        appointment.StaffId.Should().Be(_setup.Ana.Id);
        appointment.CustomerId.Should().Be(_setup.Appointments.Customers.Single().Id);
        var email = _setup.Emails.To("juan@example.com").Should().ContainSingle().Subject;
        email.Subject.Should().Be("Confirmed: Haircut on Monday, 7 December 2026 at 10:07 AM");
        email.TextBody.Should().Contain("https://bella.example/my-appointment/");
        Secrets.Hash(email.TextBody.Split("/my-appointment/")[1].Split('\n')[0].Trim()).Should().Be(appointment.ManageTokenHash);
        var entry = _setup.Audit.Entries.Should().ContainSingle(candidate => candidate.Action == AuditActions.AppointmentBooked).Subject;
        entry.Summary.Should().Be("Added an appointment: Haircut on 7 Dec 2026 10:07 with Ana at Makati.").And.NotContain("Juan");
    }

    [Fact]
    public async Task A_new_appointment_needs_the_customers_email_and_mobile()
    {
        (await BookAsync(Local(_tuesday, 10), email: "")).Error.Should().Be("Enter a valid email address.");
        (await BookAsync(Local(_tuesday, 10), mobile: "12")).Error.Should().StartWith("Enter a valid mobile number");
        (await BookAsync(Local(_tuesday, 10), name: " ")).Error.Should().StartWith("Enter the customer's name");
        _setup.Appointments.Appointments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_appointment_must_fit_the_working_hours_and_miss_other_appointments()
    {
        await BookAsync(Local(_tuesday, 10));

        (await BookAsync(Local(_tuesday, 8))).Error.Should().StartWith("Ana is not working then");
        (await BookAsync(Local(_tuesday, 10, 30), email: "maria@example.com")).Error.Should().StartWith("Ana has another appointment then");
        (await BookAsync(Local(ScheduleTestSetup.Today.AddDays(-1), 10))).Error.Should().Be("Choose a time from today on.");
        (await BookAsync(Local(_tuesday, 10, 30), email: "maria@example.com", anyone: true)).Error.Should().StartWith("Nobody who performs this service is free then");
        (await BookAsync(Local(_tuesday, 11), staffId: _setup.Cara.Id)).Error.Should().Contain("does not perform Haircut");
    }

    [Fact]
    public async Task A_branch_manager_adds_appointments_only_at_their_branch()
    {
        _setup.SignInAsManager();

        (await BookAsync(Local(_tuesday, 14), branchId: _setup.Cebu.Id, staffId: _setup.Ben.Id)).Error.Should().Be("You cannot add appointments at that branch.");
        (await BookAsync(Local(_tuesday, 14))).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Rescheduling_moves_the_appointment_into_free_time_and_tells_the_customer()
    {
        var id = (await BookAsync(Local(_tuesday, 10))).Value;
        _setup.Emails.Clear();

        (await Handler().MoveAsync(id, _setup.Ana.Id, Local(_tuesday, 10, 30), _cancellationToken)).Succeeded.Should().BeTrue("its own old time does not count as busy");

        var appointment = _setup.Appointments.Appointments.Single();
        appointment.StartUtc.Should().Be(LocalTimes.ToUtc(LocalTimes.Zone("Asia/Manila"), Local(_tuesday, 10, 30)));
        var email = _setup.Emails.To("juan@example.com").Should().ContainSingle().Subject;
        email.Subject.Should().Be("Changed: Haircut on Tuesday, 8 December 2026 at 10:30 AM");
        email.TextBody.Should().Contain("Bella Salon changed your appointment of Tuesday, 8 December 2026 at 10:00 AM");
        _setup.Audit.Entries.Last().Summary.Should().Be("Changed an appointment from Haircut on 8 Dec 2026 10:00 with Ana at Makati to Haircut on 8 Dec 2026 10:30 with Ana at Makati.");
    }

    [Fact]
    public async Task Rescheduling_respects_hours_and_other_appointments()
    {
        var first = (await BookAsync(Local(_tuesday, 10))).Value;
        await BookAsync(Local(_tuesday, 12), email: "maria@example.com");

        (await Handler().MoveAsync(first, _setup.Ana.Id, Local(_tuesday, 11, 30), _cancellationToken)).Error.Should().StartWith("Ana has another appointment then");
        (await Handler().MoveAsync(first, _setup.Ana.Id, Local(_tuesday, 16, 30), _cancellationToken)).Error.Should().StartWith("Ana is not working then");
        (await Handler().MoveAsync(first, _setup.Ana.Id, Local(_tuesday, 10), _cancellationToken)).Error.Should().Contain("already has");
        _setup.Appointments.Appointments.First().StartUtc.Hour.Should().Be(2, "10:00 in Manila is 02:00 UTC");
    }

    [Fact]
    public async Task Reassigning_needs_someone_at_the_branch_who_performs_the_service()
    {
        var anaTwo = AddHaircutStaff("Bea");
        var id = (await BookAsync(Local(_tuesday, 10))).Value;

        (await Handler().MoveAsync(id, _setup.Cara.Id, Local(_tuesday, 10), _cancellationToken)).Error.Should().Contain("does not perform Haircut");
        (await Handler().MoveAsync(id, _setup.Ben.Id, Local(_tuesday, 10), _cancellationToken)).Error.Should().Contain("not active at Makati");
        (await Handler().MoveAsync(id, anaTwo, Local(_tuesday, 10), _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Appointments.Appointments.Single().StaffId.Should().Be(anaTwo);
        (await Handler().StaffForAsync(id, _cancellationToken)).Select(member => member.Name).Should().Equal("Ana", "Bea");
    }

    [Fact]
    public async Task A_lost_race_while_moving_leaves_the_appointment_where_it_was()
    {
        var id = (await BookAsync(Local(_tuesday, 10))).Value;
        _setup.Appointments.RaceLostFor.Add(_setup.Ana.Id);

        (await Handler().MoveAsync(id, _setup.Ana.Id, Local(_tuesday, 14), _cancellationToken)).Error.Should().Be(IAppointmentStore.TimeTaken);

        _setup.Appointments.Appointments.Single().StartUtc.Should().Be(LocalTimes.ToUtc(LocalTimes.Zone("Asia/Manila"), Local(_tuesday, 10)));
    }

    [Fact]
    public async Task Cancelling_emails_the_customer_with_free_times_and_a_link_to_choose_one()
    {
        var id = (await BookAsync(Local(_tuesday, 10))).Value;
        _setup.Emails.Clear();

        (await Handler().CancelAsync(id, suggestTimes: true, _cancellationToken)).Succeeded.Should().BeTrue();

        var appointment = _setup.Appointments.Appointments.Single();
        appointment.Status.Should().Be(AppointmentStatus.Cancelled);
        appointment.CancelledBy.Should().Be(CancelledBy.Business);
        var email = _setup.Emails.To("juan@example.com").Should().ContainSingle().Subject;
        email.Subject.Should().Be("Cancelled: Haircut on Tuesday, 8 December 2026 at 10:00 AM");
        email.TextBody.Should().Contain("These times are still free for Haircut:\nTuesday, 8 December 2026 at 9:00 AM\nWednesday, 9 December 2026 at 9:00 AM");
        email.TextBody.Should().Contain($"https://bella.example/appointment/makati/{_setup.Haircut.Id}");
        (await Handler().CancelAsync(id, suggestTimes: true, _cancellationToken)).Succeeded.Should().BeFalse("it is cancelled already");
    }

    [Fact]
    public async Task Suggested_times_miss_the_time_about_to_be_blocked()
    {
        var id = (await BookAsync(Local(_tuesday, 10))).Value;
        _setup.Emails.Clear();
        var zone = LocalTimes.Zone("Asia/Manila");
        var block = new InstantRange(LocalTimes.ToUtc(zone, Local(_tuesday, 9)), LocalTimes.ToUtc(zone, Local(_tuesday, 13)));

        await Handler().CancelAsync(id, suggestTimes: true, _cancellationToken, avoid: block);

        _setup.Emails.To("juan@example.com").Single().TextBody.Should().Contain("free for Haircut:\nTuesday, 8 December 2026 at 1:00 PM\n");
    }

    [Fact]
    public async Task Cancelling_without_suggestions_sends_a_plain_notice()
    {
        var id = (await BookAsync(Local(_tuesday, 10))).Value;
        _setup.Emails.Clear();

        await Handler().CancelAsync(id, suggestTimes: false, _cancellationToken);

        _setup.Emails.To("juan@example.com").Single().TextBody.Should().NotContain("still free").And.NotContain("/appointment/");
    }

    [Fact]
    public async Task Attendance_is_marked_once_the_appointment_has_started()
    {
        var id = (await BookAsync(Local(ScheduleTestSetup.Today, 11))).Value;

        (await Handler().MarkCompletedAsync(id, _cancellationToken)).Error.Should().Contain("once it has started");
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddHours(2);
        (await Handler().MarkNoShowAsync(id, _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Appointments.Appointments.Single().Status.Should().Be(AppointmentStatus.NoShow);
        _setup.Audit.Entries.Last().Action.Should().Be(AuditActions.AppointmentNoShow);
    }

    [Fact]
    public async Task A_branch_manager_cannot_see_or_change_another_branchs_appointments()
    {
        var cebu = (await BookAsync(Local(_tuesday, 14), branchId: _setup.Cebu.Id, staffId: _setup.Ben.Id)).Value;
        await BookAsync(Local(_tuesday, 10), email: "maria@example.com");
        _setup.SignInAsManager();

        (await Handler().FindAsync(cebu, _cancellationToken)).Should().BeNull();
        (await Handler().CancelAsync(cebu, false, _cancellationToken)).Error.Should().Contain("not at one of your branches");
        (await Handler().MoveAsync(cebu, _setup.Ben.Id, Local(_tuesday, 15), _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().MarkCompletedAsync(cebu, _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().StaffForAsync(cebu, _cancellationToken)).Should().BeEmpty();
        (await Handler().CalendarAsync(_setup.Cebu.Id, _tuesday, _tuesday, null, _cancellationToken)).Should().BeNull();
        var listed = await Handler().ListAsync(new AppointmentListQuery(null, null, null, _tuesday, _tuesday, null), _cancellationToken);
        listed.Appointments.Should().ContainSingle().Which.BranchName.Should().Be("Makati");
        (await Handler().ListAsync(new AppointmentListQuery(_setup.Cebu.Id, null, null, _tuesday, _tuesday, null), _cancellationToken)).Appointments.Should().BeEmpty();
        _setup.Appointments.Appointments.Single(appointment => appointment.Id == cebu).Status.Should().Be(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task The_calendar_shows_appointments_that_keep_their_time_with_the_branch_hours()
    {
        var kept = (await BookAsync(Local(_tuesday, 10))).Value;
        var cancelled = (await BookAsync(Local(_tuesday, 12), email: "maria@example.com")).Value;
        await Handler().CancelAsync(cancelled, false, _cancellationToken);

        var calendar = (await Handler().CalendarAsync(_setup.Makati.Id, ScheduleTestSetup.Today, ScheduleTestSetup.Today.AddDays(6), null, _cancellationToken))!;

        calendar.Appointments.Select(appointment => appointment.Id).Should().Equal(kept);
        calendar.Appointments[0].Should().BeEquivalentTo(new { StaffName = "Ana", ServiceName = "Haircut", LocalStart = Local(_tuesday, 10), LocalEnd = Local(_tuesday, 11), StatusText = "Confirmed" });
        calendar.Staff.Select(member => member.Name).Should().Equal("Ana", "Cara");
        calendar.OpenHours[_tuesday].Should().Equal(new TimeOfDayRange(9 * 60, 17 * 60));
        calendar.OpenHours[ScheduleTestSetup.Today.AddDays(5)].Should().BeEmpty("Saturday is closed");
        calendar.Today.Should().Be(ScheduleTestSetup.Today);
        (await Handler().CalendarAsync(_setup.Makati.Id, _tuesday, _tuesday, _setup.Cara.Id, _cancellationToken))!.Appointments.Should().BeEmpty("one person's view");
    }

    [Fact]
    public async Task The_list_filters_by_status_staff_search_and_upcoming()
    {
        var first = (await BookAsync(Local(ScheduleTestSetup.Today, 11))).Value;
        var second = (await BookAsync(Local(_tuesday, 10), email: "maria@example.com", name: "Maria Santos")).Value;
        await Handler().CancelAsync(second, false, _cancellationToken);
        var week = new AppointmentListQuery(null, null, null, ScheduleTestSetup.Today, ScheduleTestSetup.Today.AddDays(6), null);

        (await Handler().ListAsync(week, _cancellationToken)).Appointments.Select(appointment => appointment.Id).Should().Equal(first, second);
        (await Handler().ListAsync(week with { Status = AppointmentStatus.Cancelled }, _cancellationToken)).Appointments.Single().StatusText.Should().Be("Cancelled by the business");
        (await Handler().ListAsync(week with { Search = "santos" }, _cancellationToken)).Appointments.Single().Id.Should().Be(second);
        (await Handler().ListAsync(week with { StaffId = _setup.Cara.Id }, _cancellationToken)).Appointments.Should().BeEmpty();
        (await Handler().ListAsync(week with { UpcomingOnly = true, StaffId = _setup.Ana.Id }, _cancellationToken)).Appointments.Single().Id.Should().Be(first);
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(90);
        (await Handler().ListAsync(week with { UpcomingOnly = true }, _cancellationToken)).Appointments.Should().ContainSingle("it has started but not ended");
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddHours(3);
        (await Handler().ListAsync(week with { UpcomingOnly = true }, _cancellationToken)).Appointments.Should().BeEmpty();
    }

    [Fact]
    public async Task Free_starts_guide_the_admin_from_now_on_without_the_customer_rules()
    {
        await BookAsync(Local(ScheduleTestSetup.Today, 13));

        var starts = await Handler().FreeStartsAsync(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, ScheduleTestSetup.Today, _cancellationToken);

        starts.Select(slot => slot.LocalStart.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)).Should()
            .Equal("10:00", "10:30", "11:00", "11:30", "12:00", "14:00", "14:30", "15:00", "15:30", "16:00");
    }

    private AppointmentsHandler Handler() => _setup.AppointmentsHandler();

    private Task<Domain.Result<Guid>> BookAsync(
        DateTime localStart,
        string email = "juan@example.com",
        string mobile = "0917 123 4567",
        string name = "Juan dela Cruz",
        Guid? branchId = null,
        Guid? staffId = null,
        bool anyone = false) =>
        Handler().BookAsync(
            new NewAppointmentInput(branchId ?? _setup.Makati.Id, _setup.Haircut.Id, anyone ? null : staffId ?? _setup.Ana.Id, localStart, name, email, mobile, null),
            _cancellationToken);

    private Guid AddHaircutStaff(string name)
    {
        var member = new Domain.Catalog.Staff(_setup.Makati.Id, name, ScheduleTestSetup.Now);
        member.AssignToClient(_setup.ClientId);
        var link = new Domain.Catalog.StaffService(member.Id, _setup.Haircut.Id, ScheduleTestSetup.Now);
        link.AssignToClient(_setup.ClientId);
        _setup.Catalog.Staff.Add(member);
        _setup.Catalog.StaffServices.Add(link);
        return member.Id;
    }

    private static DateTime Local(DateOnly date, int hour, int minute = 0) => ScheduleTestSetup.Local(date, hour, minute);
}
