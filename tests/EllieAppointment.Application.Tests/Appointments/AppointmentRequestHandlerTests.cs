using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Application.Tests.Email;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>
/// The public appointment flow over in-memory stores: Makati is open 09:00-17:00 on weekdays, Haircut takes an hour
/// and is done by Ana there. Now is Monday 7 December 2026, 10:00 in Manila.
/// </summary>
public sealed class AppointmentRequestHandlerTests : IAsyncLifetime
{
    private static readonly Uri _site = new("https://bella.example/");

    private readonly ScheduleTestSetup _setup = new();
    private readonly FakeAlertRecipients _recipients = new();
    private readonly RecordingOutbox _emails = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_request_holds_the_time_and_emails_a_code()
    {
        var held = await HoldAsync(At(10));

        held.Succeeded.Should().BeTrue(held.Error);
        held.Value!.CodeSent.Should().BeTrue();
        var hold = _setup.Appointments.Appointments.Should().ContainSingle().Subject;
        hold.Id.Should().Be(held.Value.AppointmentId);
        hold.Status.Should().Be(AppointmentStatus.Unverified);
        hold.StaffId.Should().Be(_setup.Ana.Id);
        hold.CustomerEmail.Should().Be("juan@example.com");
        hold.HoldExpiresUtc.Should().Be(ScheduleTestSetup.Now.AddMinutes(10));
        var email = _emails.To("juan@example.com").Should().ContainSingle().Subject;
        email.Subject.Should().MatchRegex("^[0-9]{6} is your code for Bella Salon$");
        email.TextBody.Should().Contain("Haircut (1 hr)").And.Contain("Tuesday, 8 December 2026 at 10:00 AM").And.Contain("With Ana").And.Contain("10 minutes");
        _setup.Appointments.Inquiries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_held_time_is_no_longer_offered_until_the_hold_expires()
    {
        await HoldAsync(At(10));

        (await Starts()).Should().NotContain(At(10)).And.Contain(At(11));

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(10);
        (await Starts()).Should().Contain(At(10));
        (await HoldAsync(At(10), "maria@example.com")).Succeeded.Should().BeTrue("the expired hold freed the time");
    }

    [Fact]
    public async Task The_right_code_confirms_the_appointment_and_emails_the_customer_and_the_owner()
    {
        var held = (await HoldAsync(At(10), notes: "Short <b>please</b>")).Value!;
        var code = _emails.LastCodeTo("juan@example.com");

        var confirmed = await Handler().EnterCodeAsync(held.AppointmentId, $" {code} ", _site, _cancellationToken);

        confirmed.Succeeded.Should().BeTrue(confirmed.Error);
        confirmed.Value!.ConfirmationSent.Should().BeTrue();
        var appointment = _setup.Appointments.Appointments.Single();
        appointment.Status.Should().Be(AppointmentStatus.Confirmed);
        appointment.CustomerId.Should().Be(_setup.Appointments.Customers.Single().Id);
        var confirmation = _emails.To("juan@example.com").Last();
        confirmation.Subject.Should().Be("Confirmed: Haircut on Tuesday, 8 December 2026 at 10:00 AM");
        confirmation.TextBody.Should().Contain($"https://bella.example/my-appointment/{confirmed.Value.ManageToken}");
        var alert = _emails.To(FakeAlertRecipients.Owner).Should().ContainSingle().Subject;
        alert.Subject.Should().StartWith("New appointment: Haircut");
        alert.ReplyTo.Should().Be("juan@example.com");
        alert.TextBody.Should().Contain("Juan dela Cruz").And.Contain("0917 123 4567").And.Contain("Notes: Short <b>please</b>");
        alert.HtmlBody.Should().Contain("Short &lt;b&gt;please&lt;/b&gt;").And.NotContain("<b>please</b>");
    }

    [Fact]
    public async Task The_alert_goes_to_the_branchs_managers_instead_of_the_owner()
    {
        _recipients.Managers[_setup.Makati.Id] = ["mark@bella.example", "mia@bella.example"];
        var held = (await HoldAsync(At(10))).Value!;

        await Handler().EnterCodeAsync(held.AppointmentId, _emails.LastCodeTo("juan@example.com"), _site, _cancellationToken);

        _emails.To("mark@bella.example").Should().ContainSingle();
        _emails.To("mia@bella.example").Should().ContainSingle();
        _emails.To(FakeAlertRecipients.Owner).Should().BeEmpty();
    }

    [Fact]
    public async Task Wrong_codes_count_down_and_the_last_one_releases_the_time()
    {
        var held = (await HoldAsync(At(10))).Value!;
        var right = _emails.LastCodeTo("juan@example.com");
        var wrong = right == "000000" ? "111111" : "000000";

        (await Handler().EnterCodeAsync(held.AppointmentId, "12ab56", _site, _cancellationToken)).Error.Should().Be("Enter the 6-digit code from the email.");
        (await Handler().EnterCodeAsync(held.AppointmentId, wrong, _site, _cancellationToken)).Error.Should().Be("That code is not right. You can try 4 more times.");
        for (var attempt = 2; attempt < Appointment.MaxCodeAttempts - 1; attempt++)
        {
            await Handler().EnterCodeAsync(held.AppointmentId, wrong, _site, _cancellationToken);
        }

        (await Handler().EnterCodeAsync(held.AppointmentId, wrong, _site, _cancellationToken)).Error.Should().Be("That code is not right. You can try once more.");
        (await Handler().EnterCodeAsync(held.AppointmentId, wrong, _site, _cancellationToken)).Error.Should().Contain("wrong too many times");
        (await Handler().EnterCodeAsync(held.AppointmentId, right, _site, _cancellationToken)).Error.Should().Contain("expired");
        (await Starts()).Should().Contain(At(10));
    }

    [Fact]
    public async Task A_code_entered_too_late_is_refused()
    {
        var held = (await HoldAsync(At(10))).Value!;
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(10);

        var late = await Handler().EnterCodeAsync(held.AppointmentId, _emails.LastCodeTo("juan@example.com"), _site, _cancellationToken);

        late.Error.Should().Be("This request has expired. Please choose a time again.");
        _setup.Appointments.Customers.Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_code_replaces_the_old_one_after_a_minute()
    {
        var held = (await HoldAsync(At(10))).Value!;
        var first = _emails.LastCodeTo("juan@example.com");

        (await Handler().ResendCodeAsync(held.AppointmentId, _cancellationToken)).Error.Should().Contain("wait a minute");
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(1);
        (await Handler().ResendCodeAsync(held.AppointmentId, _cancellationToken)).Succeeded.Should().BeTrue();
        var second = _emails.LastCodeTo("juan@example.com");

        _emails.To("juan@example.com").Should().HaveCount(2);
        if (first != second)
        {
            (await Handler().EnterCodeAsync(held.AppointmentId, first, _site, _cancellationToken)).Error.Should().Contain("not right");
        }

        (await Handler().EnterCodeAsync(held.AppointmentId, second, _site, _cancellationToken)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task The_code_goes_ahead_of_other_emails_and_only_while_the_time_is_held()
    {
        var held = (await HoldAsync(At(10))).Value!;

        held.CodeSent.Should().BeTrue();
        var code = _emails.QueuedTo("juan@example.com").Should().ContainSingle().Subject;
        code.Kind.Should().Be(EmailKind.AppointmentCode);
        code.SendBefore.Should().Be(ScheduleTestSetup.Now.AddMinutes(10), "a code that arrives after the hold is no use");
        code.Message.SenderName.Should().Be("Bella Salon", "customers see the business as the sender");
    }

    [Fact]
    public async Task Any_available_gives_the_time_to_the_free_person_with_the_fewest_appointments_that_day()
    {
        var dina = AddHaircutStaff("Dina");
        await HoldAsync(At(9), "first@example.com", staffId: dina.Id);

        var held = await HoldAsync(At(14), anyStaff: true);

        held.Succeeded.Should().BeTrue(held.Error);
        _setup.Appointments.Appointments.Single(appointment => appointment.Id == held.Value!.AppointmentId).StaffId.Should().Be(_setup.Ana.Id, "Dina already has one that day");
    }

    [Fact]
    public async Task Any_available_skips_a_person_whose_time_was_taken_a_moment_earlier()
    {
        var dina = AddHaircutStaff("Dina");
        _setup.Appointments.RaceLostFor.Add(_setup.Ana.Id);
        _setup.Appointments.RaceLostFor.Add(dina.Id);
        _setup.Appointments.RaceLostFor.Remove(FirstPick(dina).Id == dina.Id ? _setup.Ana.Id : dina.Id);

        var held = await HoldAsync(At(10), anyStaff: true);

        held.Succeeded.Should().BeTrue(held.Error);
        _setup.Appointments.Appointments.Single().StaffId.Should().NotBe(FirstPick(dina).Id, "the first choice lost the race");
    }

    [Fact]
    public async Task A_time_taken_before_it_could_be_held_is_kept_as_an_appointment_request()
    {
        await HoldAsync(At(10), "first@example.com");

        var second = await HoldAsync(At(10), "maria@example.com");

        second.Error.Should().Be(AppointmentRequestHandler.SlotTaken);
        var inquiry = _setup.Appointments.Inquiries.Should().ContainSingle().Subject;
        inquiry.Kind.Should().Be(InquiryKind.AppointmentRequest);
        inquiry.Email.Should().Be("maria@example.com");
        inquiry.BranchId.Should().Be(_setup.Makati.Id);
        inquiry.ServiceId.Should().Be(_setup.Haircut.Id);
        inquiry.StaffId.Should().Be(_setup.Ana.Id);
        inquiry.RequestedStartUtc.Should().Be(At(10));
        _emails.To("maria@example.com").Should().BeEmpty();
    }

    [Fact]
    public async Task A_lost_race_for_a_chosen_person_is_also_kept_as_a_request()
    {
        _setup.Appointments.RaceLostFor.Add(_setup.Ana.Id);

        (await HoldAsync(At(10))).Error.Should().Be(AppointmentRequestHandler.SlotTaken);

        _setup.Appointments.Inquiries.Should().ContainSingle();
    }

    public static TheoryData<string, int, int> TimesNotOffered => new()
    {
        { "in the past", -1, 9 * 60 },
        { "inside the minimum notice", 0, 11 * 60 },
        { "after closing", 1, 17 * 60 },
        { "an hour does not fit before closing", 1, (16 * 60) + 30 },
        { "off the slot grid", 1, (10 * 60) + 10 },
        { "a Saturday", 5, 10 * 60 },
        { "beyond the days ahead", 61, 10 * 60 },
    };

    [Theory]
    [MemberData(nameof(TimesNotOffered))]
    public async Task A_time_that_is_not_offered_is_refused(string reason, int daysFromToday, int minuteOfDay)
    {
        var held = await HoldAsync(LocalTimes.ToUtc(Manila, ScheduleTestSetup.Today.AddDays(daysFromToday), minuteOfDay));

        held.Error.Should().Be(AppointmentRequestHandler.SlotTaken, reason);
        _setup.Appointments.Appointments.Should().BeEmpty();
        _emails.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_branch_service_or_staff_member_that_do_not_fit_together_is_refused()
    {
        var color = _setup.Catalog.Services.Single(service => service.Name == "Hair color");

        (await HoldAsync(At(10), branchId: _setup.Cebu.Id, staffId: _setup.Ana.Id)).Error.Should().Contain("does not perform this service", "Ana works in Makati");
        (await HoldAsync(At(10), staffId: _setup.Cara.Id)).Error.Should().Contain("does not perform this service", "Cara does not cut hair");
        (await HoldAsync(At(10), serviceId: color.Id, branchId: _setup.Cebu.Id, anyStaff: true)).Error.Should().Contain("not offered at this branch");
        (await HoldAsync(At(10), serviceId: Guid.NewGuid())).Error.Should().Contain("not offered at this branch");
        (await HoldAsync(At(10), branchId: Guid.NewGuid())).Error.Should().Contain("not offered at this branch");
        _setup.Appointments.Appointments.Should().BeEmpty();
        _setup.Appointments.Inquiries.Should().BeEmpty("nothing valid was asked for");
    }

    [Theory]
    [InlineData("", "juan@example.com", "0917 123 4567", true, "Enter your name")]
    [InlineData("Juan", "not-an-email", "0917 123 4567", true, "valid email")]
    [InlineData("Juan", "Juan <juan@example.com>", "0917 123 4567", true, "valid email")]
    [InlineData("Juan", "juan@example.com", "", true, "valid mobile")]
    [InlineData("Juan", "juan@example.com", "0917 123 4567", false, "privacy notice")]
    public async Task Contact_details_are_checked_on_the_server(string name, string email, string mobile, bool accepted, string message)
    {
        var request = Request(At(10)) with { Name = name, Email = email, Mobile = mobile, AcceptedPrivacyNotice = accepted };

        (await Handler().HoldAsync(request, _cancellationToken)).Error.Should().Contain(message);
        _setup.Appointments.Appointments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_filled_honeypot_is_refused_without_holding_or_emailing()
    {
        var request = Request(At(10)) with { Honeypot = "https://spam.example" };

        (await Handler().HoldAsync(request, _cancellationToken)).Succeeded.Should().BeFalse();
        _setup.Appointments.Appointments.Should().BeEmpty();
        _setup.Appointments.Inquiries.Should().BeEmpty();
        _emails.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task One_email_address_gets_a_limited_number_of_requests_an_hour()
    {
        for (var hour = 9; hour < 14; hour++)
        {
            (await HoldAsync(At(hour), "Juan@Example.com")).Succeeded.Should().BeTrue();
        }

        (await HoldAsync(At(14))).Error.Should().Contain("last hour");

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(61);
        (await HoldAsync(At(15))).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task The_code_page_shows_no_personal_details_and_the_private_link_shows_the_appointment()
    {
        var held = (await HoldAsync(At(10))).Value!;

        var pending = (await Handler().FindPendingAsync(held.AppointmentId, _cancellationToken))!;
        pending.MaskedEmail.Should().Be("j***@example.com");
        pending.IsHolding.Should().BeTrue();
        pending.LocalHoldExpires.Should().Be(new DateTime(2026, 12, 7, 10, 10, 0));
        pending.StaffName.Should().Be("Ana");

        var token = (await Handler().EnterCodeAsync(held.AppointmentId, _emails.LastCodeTo("juan@example.com"), _site, _cancellationToken)).Value!.ManageToken;
        var summary = (await _setup.ManageHandler().FindAsync(token, _cancellationToken))!.Appointment;
        summary.Status.Should().Be(AppointmentStatus.Confirmed);
        summary.LocalStart.Should().Be(new DateTime(2026, 12, 8, 10, 0, 0));
        summary.CustomerMobile.Should().Be("0917 123 4567");
        (await _setup.ManageHandler().FindAsync(Secrets.NewToken(), _cancellationToken)).Should().BeNull();
        (await _setup.ManageHandler().FindAsync(null, _cancellationToken)).Should().BeNull();
        (await Handler().FindPendingAsync(Guid.NewGuid(), _cancellationToken)).Should().BeNull();

        _setup.Clock.UtcNow = At(11) + Appointment.ManageLinkAfterEnd;
        (await _setup.ManageHandler().FindAsync(token, _cancellationToken)).Should().BeNull("the link has expired");
    }

    private static TimeZoneInfo Manila => LocalTimes.Zone("Asia/Manila");

    private DateTimeOffset At(int hour) => LocalTimes.ToUtc(Manila, _tuesday, hour * 60);

    private AppointmentRequestHandler Handler() =>
        new(_setup.Slots(), _setup.Appointments, _setup.Catalog, _recipients, _emails, new AppointmentSettings(), _setup.Clock);

    private AppointmentRequest Request(DateTimeOffset start, string email = "juan@example.com", Guid? branchId = null, Guid? serviceId = null, Guid? staffId = default, string? notes = null) =>
        new(branchId ?? _setup.Makati.Id, serviceId ?? _setup.Haircut.Id, staffId, start, "Juan dela Cruz", email, "0917 123 4567", notes, AcceptedPrivacyNotice: true, Honeypot: null);

    private Task<Domain.Result<HeldRequest>> HoldAsync(DateTimeOffset start, string email = "juan@example.com", Guid? branchId = null, Guid? serviceId = null, Guid? staffId = null, string? notes = null, bool anyStaff = false) =>
        Handler().HoldAsync(Request(start, email, branchId, serviceId, staffId ?? (anyStaff ? null : _setup.Ana.Id), notes), _cancellationToken);

    private async Task<IReadOnlyList<DateTimeOffset>> Starts() =>
        (await _setup.Slots().FindAsync(new SlotQuery(_setup.Makati.Id, _setup.Haircut.Id, null, _tuesday, _tuesday), _cancellationToken)).Value!
            .Select(slot => slot.Start).ToList();

    private Staff AddHaircutStaff(string name)
    {
        var member = new Staff(_setup.Makati.Id, name, ScheduleTestSetup.Now);
        member.AssignToClient(_setup.ClientId);
        var link = new StaffService(member.Id, _setup.Haircut.Id, ScheduleTestSetup.Now);
        link.AssignToClient(_setup.ClientId);
        _setup.Catalog.Staff.Add(member);
        _setup.Catalog.StaffServices.Add(link);
        return member;
    }

    /// <summary>Who the assignment rule picks between Ana and <paramref name="other"/> when neither has appointments.</summary>
    private Staff FirstPick(Staff other) => new[] { _setup.Ana, other }.OrderBy(member => member.Id).First();
}
