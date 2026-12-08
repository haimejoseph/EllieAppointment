using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>
/// The follow-up list over in-memory stores. Now is Monday 7 December 2026, 10:00 in Manila. Juan's haircut on
/// Tuesday was cancelled by the business, Maria never entered her code, Pedro sent a message to Makati, and Rosa
/// one to Cebu. Mark manages Makati.
/// </summary>
public sealed class FollowUpsHandlerTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo _manila = LocalTimes.Zone("Asia/Manila");
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);
    private Guid _juanId;
    private Guid _confirmedId;

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
        _juanId = (await BookAsync(10, "juan@example.com", "Juan dela Cruz")).Value;
        await _setup.AppointmentsHandler().CancelAsync(_juanId, suggestTimes: false, _cancellationToken);
        _confirmedId = (await BookAsync(15, "ana@example.com", "Still Coming")).Value;

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(5);
        var requests = new AppointmentRequestHandler(_setup.Slots(), _setup.Appointments, _setup.Catalog, _setup.Alerts, _setup.Emails, new AppointmentSettings(), _setup.Clock);
        (await requests.HoldAsync(
            new AppointmentRequest(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, LocalTimes.ToUtc(_manila, _tuesday, 13 * 60), "Maria Santos", "maria@example.com", "0918 000 0000", null, AcceptedPrivacyNotice: true, Honeypot: null),
            _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Appointments.Inquiries.Add(Inquiry.ForMessage(_setup.Makati.Id, "Pedro Reyes", "pedro@example.com", null, "Do you do color?", ScheduleTestSetup.Now.AddMinutes(6)));
        _setup.Appointments.Inquiries.Add(Inquiry.ForMessage(_setup.Cebu.Id, "=Rosa", "rosa@example.com", "0919 555 1234", "Open on Sunday?", ScheduleTestSetup.Now.AddMinutes(7)));
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(30);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_list_has_unfinished_requests_cancellations_and_messages_newest_first()
    {
        var report = await Handler().ListAsync(Query(), _cancellationToken);

        report.Rows.Select(row => (row.Name, row.KindText)).Should().Equal(
            ("=Rosa", "Contact message"), ("Pedro Reyes", "Contact message"), ("Maria Santos", "Not verified"), ("Juan dela Cruz", "Cancelled by the business"));
        report.Rows[2].Should().BeEquivalentTo(new { ServiceName = "Haircut", StaffName = "Ana", LocalStart = ScheduleTestSetup.Local(_tuesday, 13), BranchName = "Makati" });
        report.Rows.Should().NotContain(row => row.Id == _confirmedId);
    }

    [Fact]
    public async Task A_hold_joins_the_list_only_once_it_has_expired()
    {
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(10);

        (await Handler().ListAsync(Query(), _cancellationToken)).Rows.Should().NotContain(row => row.Name == "Maria Santos");
    }

    [Fact]
    public async Task The_list_filters_by_branch_kind_contacted_and_received_date()
    {
        (await Handler().ListAsync(Query() with { BranchId = _setup.Cebu.Id }, _cancellationToken)).Rows.Should().ContainSingle().Which.Name.Should().Be("=Rosa");
        (await Handler().ListAsync(Query() with { Kind = FollowUpKind.Cancelled }, _cancellationToken)).Rows.Should().ContainSingle().Which.Id.Should().Be(_juanId);
        await Handler().RecordAsync(new FollowUpInput(_juanId, false, true, FollowUpOutcome.Booked, null), _cancellationToken);
        (await Handler().ListAsync(Query() with { Contacted = true }, _cancellationToken)).Rows.Should().ContainSingle().Which.Id.Should().Be(_juanId);
        (await Handler().ListAsync(Query() with { Contacted = false }, _cancellationToken)).Rows.Should().HaveCount(3);
        (await Handler().ListAsync(Query() with { From = _tuesday, To = _tuesday }, _cancellationToken)).Rows.Should().BeEmpty("everything came in on Monday");
    }

    [Fact]
    public async Task Recording_a_follow_up_keeps_the_notes_and_audits_without_personal_details()
    {
        var pedro = _setup.Appointments.Inquiries.Single(inquiry => inquiry.Name == "Pedro Reyes");

        (await Handler().RecordAsync(new FollowUpInput(pedro.Id, true, true, FollowUpOutcome.NoReply, "  Called twice  "), _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().RecordAsync(new FollowUpInput(_juanId, false, true, FollowUpOutcome.Booked, "Moved to Friday"), _cancellationToken)).Succeeded.Should().BeTrue();

        pedro.FollowUp.Should().BeEquivalentTo(new { Contacted = true, Outcome = FollowUpOutcome.NoReply, Notes = "Called twice", UpdatedUtc = _setup.Clock.UtcNow });
        _setup.Appointments.Appointments.Single(appointment => appointment.Id == _juanId).FollowUp.Notes.Should().Be("Moved to Friday");
        _setup.Audit.Entries.Where(entry => entry.Action == AuditActions.FollowUpRecorded).Select(entry => entry.Summary).Should().Equal(
            "Recorded a follow-up: contacted, no reply.", "Recorded a follow-up: contacted, made an appointment.");
        (await Handler().RecordAsync(new FollowUpInput(_juanId, false, true, FollowUpOutcome.Other, new string('x', FollowUp.MaxNotesLength + 1)), _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().RecordAsync(new FollowUpInput(_confirmedId, false, true, FollowUpOutcome.Other, null), _cancellationToken)).Error.Should().Be("This appointment is not on the follow-up list.");
    }

    [Fact]
    public async Task A_branch_manager_sees_and_records_only_their_branchs_entries()
    {
        _setup.SignInAsManager();
        var rosa = _setup.Appointments.Inquiries.Single(inquiry => inquiry.Email == "rosa@example.com");

        (await Handler().ListAsync(Query(), _cancellationToken)).Rows.Should().HaveCount(3).And.NotContain(row => row.Id == rosa.Id);
        (await Handler().ListAsync(Query() with { BranchId = _setup.Cebu.Id }, _cancellationToken)).Rows.Should().BeEmpty();
        (await Handler().RecordAsync(new FollowUpInput(rosa.Id, true, true, FollowUpOutcome.Other, null), _cancellationToken)).Error.Should().Contain("not at one of your branches");
        rosa.FollowUp.Contacted.Should().BeFalse();
    }

    [Fact]
    public async Task The_export_has_the_filtered_rows_with_formulas_defused_and_is_audited()
    {
        var csv = await Handler().ExportAsync(Query() with { BranchId = _setup.Cebu.Id }, _cancellationToken);

        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].Should().StartWith("Received,Kind,Branch,Name,Email,Mobile");
        lines.Should().HaveCount(2);
        lines[1].Should().Be("2026-12-07 10:07,Contact message,Cebu,'=Rosa,rosa@example.com,0919 555 1234,,,,Open on Sunday?,No,,");
        _setup.Audit.Entries.Should().ContainSingle(entry => entry.Action == AuditActions.FollowUpsExported).Which.Summary.Should().NotContain("Rosa");
    }

    private FollowUpsHandler Handler() => _setup.FollowUpsHandler();

    private static FollowUpQuery Query() => new(null, ScheduleTestSetup.Today.AddDays(-7), ScheduleTestSetup.Today);

    private Task<Domain.Result<Guid>> BookAsync(int hour, string email, string name) =>
        _setup.AppointmentsHandler().BookAsync(
            new NewAppointmentInput(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, ScheduleTestSetup.Local(_tuesday, hour), name, email, "0917 123 4567", null),
            _cancellationToken);
}
