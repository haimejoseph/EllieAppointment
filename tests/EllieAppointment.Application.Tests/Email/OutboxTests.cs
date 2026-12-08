using EllieAppointment.Application.Email;
using EllieAppointment.Application.Tests.Appointments;
using EllieAppointment.Application.Tests.SuperAdmin;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Tests.Email;

public sealed class OutboxTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 2, 0, 0, TimeSpan.Zero);

    private readonly FakeOutboxStore _store = new();
    private readonly ScriptedEmailSender _sender = new();
    private readonly FakeAccounts _accounts = new();
    private readonly ManualClock _clock = new(_now);
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly Guid _clientId = Guid.NewGuid();
    private int _wakeUps;

    [Fact]
    public async Task Queueing_stores_the_email_for_the_current_client_and_wakes_the_worker()
    {
        var message = new EmailContent().Paragraph("Hi").ToMessage("ana@example.com", "Confirmed", "branch@example.com", "Bella Salon");

        await Outbox().QueueAsync(message, EmailKind.Confirmation, _cancellationToken, sendBefore: _now.AddDays(1));

        var stored = _store.Emails.Should().ContainSingle().Subject;
        stored.ClientId.Should().Be(_clientId);
        stored.Kind.Should().Be(EmailKind.Confirmation);
        stored.SendBeforeUtc.Should().Be(_now.AddDays(1));
        stored.Content.Should().Be(new OutboxContent("ana@example.com", "Confirmed", message.TextBody, message.HtmlBody, "branch@example.com", "Bella Salon"));
        _wakeUps.Should().Be(1);
        _sender.Received.Should().BeEmpty("the worker sends it, not the request");
    }

    [Fact]
    public async Task Due_emails_are_sent_codes_first_with_the_outbox_id_as_idempotency_key()
    {
        await QueueAsync("first@example.com", EmailKind.Confirmation);
        _clock.UtcNow = _now.AddSeconds(1);
        await QueueAsync("second@example.com", EmailKind.NewAppointmentAlert);
        _clock.UtcNow = _now.AddSeconds(2);
        await QueueAsync("code@example.com", EmailKind.AppointmentCode);

        var result = await Dispatcher().SendDueAsync(_cancellationToken);

        result.Should().Be(new DispatchResult(3, 0, 0));
        _sender.Received.Select(message => message.To).Should().Equal("code@example.com", "first@example.com", "second@example.com");
        _sender.Received[0].SenderName.Should().Be("Bella Salon");
        _sender.Received[0].ReplyTo.Should().Be("branch@example.com");
        _sender.Received.Select(message => message.IdempotencyKey).Should().Equal(_store.Emails.OrderBy(email => email.Priority).ThenBy(email => email.CreatedUtc).Select(email => email.Id.ToString()));
        _store.Emails.Should().AllSatisfy(email =>
        {
            email.Status.Should().Be(OutboxStatus.Sent);
            email.Content.Should().BeNull();
        });
    }

    [Fact]
    public async Task A_failed_email_is_kept_and_sent_on_a_later_run()
    {
        await QueueAsync("ana@example.com", EmailKind.Confirmation);
        _sender.NextResults.Enqueue(_ => EmailSendResult.Failed("Resend answered 503 (no details).", isTransient: true));

        (await Dispatcher().SendDueAsync(_cancellationToken)).Should().Be(new DispatchResult(0, 1, 0));
        (await Dispatcher().SendDueAsync(_cancellationToken)).Total.Should().Be(0, "it waits a minute before the next try");

        _clock.UtcNow = _now.AddMinutes(1);
        (await Dispatcher().SendDueAsync(_cancellationToken)).Should().Be(new DispatchResult(1, 0, 0));

        _sender.Received.Should().HaveCount(2);
        _sender.Received.Select(message => message.IdempotencyKey).Distinct().Should().ContainSingle("both tries are the same email to the provider");
        var email = _store.Emails.Single();
        email.Status.Should().Be(OutboxStatus.Sent);
        email.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task A_provider_error_that_throws_does_not_stop_the_queue()
    {
        await QueueAsync("ana@example.com", EmailKind.Confirmation);
        _clock.UtcNow = _now.AddSeconds(1);
        await QueueAsync("ben@example.com", EmailKind.Confirmation);
        _sender.NextResults.Enqueue(_ => throw new HttpRequestException("boom"));

        var result = await Dispatcher().SendDueAsync(_cancellationToken);

        result.Should().Be(new DispatchResult(1, 1, 0));
        var failed = _store.Emails.Single(email => email.Status == OutboxStatus.Pending);
        failed.LastError.Should().Be("Unexpected HttpRequestException.");
        failed.Content!.ToAddress.Should().Be("ana@example.com", "it is tried again later");
    }

    [Fact]
    public async Task An_email_past_its_use_is_not_sent()
    {
        await QueueAsync("ana@example.com", EmailKind.AppointmentCode, sendBefore: _now.AddMinutes(10));
        _clock.UtcNow = _now.AddMinutes(10);

        var result = await Dispatcher().SendDueAsync(_cancellationToken);

        result.Should().Be(new DispatchResult(0, 0, 1));
        _sender.Received.Should().BeEmpty();
        _store.Emails.Single().Status.Should().Be(OutboxStatus.Expired);
    }

    [Fact]
    public async Task Super_admins_are_warned_once_a_day_when_the_warning_level_is_reached()
    {
        _accounts.SuperAdminEmails.AddRange(["me@example.com", "partner@example.com"]);
        for (var count = 0; count < 3; count++)
        {
            await QueueAsync($"customer{count}@example.com", EmailKind.Confirmation);
        }

        await Dispatcher(warningAt: 4).SendDueAsync(_cancellationToken);
        _sender.Received.Should().HaveCount(3, "3 is below the warning level");

        await QueueAsync("customer3@example.com", EmailKind.Confirmation);
        await Dispatcher(warningAt: 4).SendDueAsync(_cancellationToken);
        await Dispatcher(warningAt: 4).SendDueAsync(_cancellationToken);

        var warnings = _store.Emails.Where(email => email.Kind == EmailKind.DailyLimitWarning).ToList();
        warnings.Should().HaveCount(2, "one to each super-admin");
        _sender.Received.Where(message => message.Subject.StartsWith("Email warning", StringComparison.Ordinal)).Select(message => message.To)
            .Should().BeEquivalentTo(["me@example.com", "partner@example.com"]);
        _sender.Received.Last().TextBody.Should().Contain("Codes are sent before other emails");

        await QueueAsync("customer4@example.com", EmailKind.Confirmation);
        await Dispatcher(warningAt: 4).SendDueAsync(_cancellationToken);
        _store.Emails.Count(email => email.Kind == EmailKind.DailyLimitWarning).Should().Be(2, "the same day warns once");

        _clock.UtcNow = _now.AddDays(1);
        for (var count = 0; count < 4; count++)
        {
            await QueueAsync($"next{count}@example.com", EmailKind.Confirmation);
        }

        await Dispatcher(warningAt: 4).SendDueAsync(_cancellationToken);
        _store.Emails.Count(email => email.Kind == EmailKind.DailyLimitWarning).Should().Be(4, "a new day (UTC) warns again");
    }

    [Fact]
    public async Task The_summary_counts_today_waiting_and_recent_failures()
    {
        await QueueAsync("sent@example.com", EmailKind.Confirmation);
        await QueueAsync("refused@example.com", EmailKind.Confirmation);
        await Dispatcher().SendDueAsync(_cancellationToken);
        _sender.NextResults.Enqueue(_ => EmailSendResult.Failed("Resend answered 422 (validation_error).", isTransient: false));
        await QueueAsync("bad@example.com", EmailKind.Confirmation);
        await Dispatcher().SendDueAsync(_cancellationToken);
        _clock.UtcNow = _now.AddSeconds(1);
        await QueueAsync("waiting@example.com", EmailKind.Confirmation);

        (await Dispatcher().SummarizeAsync(_cancellationToken)).Should().Be(new OutboxSummary(2, 1, 1, 80));
    }

    private Task QueueAsync(string to, EmailKind kind, DateTimeOffset? sendBefore = null) =>
        Outbox().QueueAsync(new EmailContent().Paragraph("Hi").ToMessage(to, $"About {to}", "branch@example.com", "Bella Salon"), kind, _cancellationToken, sendBefore);

    private EmailOutbox Outbox() => new(_store, new CountingSignal(() => _wakeUps++), new FixedClient(_clientId), _clock);

    private OutboxDispatcher Dispatcher(int warningAt = 80) => new(_store, _sender, _accounts, new EmailLimits(warningAt), _clock);

    private sealed class CountingSignal(Action onQueued) : IOutboxSignal
    {
        public Task EmailQueuedAsync(CancellationToken cancellationToken)
        {
            onQueued();
            return Task.CompletedTask;
        }
    }
}
