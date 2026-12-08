using EllieAppointment.Domain.Email;

namespace EllieAppointment.Domain.Tests.Email;

public sealed class OutboxEmailTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 2, 0, 0, TimeSpan.Zero);
    private static readonly OutboxContent _content = new("ana@example.com", "123456 is your code", "Text", "<p>Html</p>", "branch@example.com", "Bella Salon");

    [Fact]
    public void A_queued_email_is_due_at_once_with_its_content()
    {
        var email = OutboxEmail.Queue(Guid.NewGuid(), EmailKind.Confirmation, _content, _now);

        email.Status.Should().Be(OutboxStatus.Pending);
        email.IsDue(_now).Should().BeTrue();
        email.Content.Should().Be(_content);
    }

    [Theory]
    [InlineData(EmailKind.AppointmentCode, EmailKinds.Urgent)]
    [InlineData(EmailKind.AccountLink, EmailKinds.Urgent)]
    [InlineData(EmailKind.DailyLimitWarning, EmailKinds.Urgent)]
    [InlineData(EmailKind.Confirmation, EmailKinds.Normal)]
    [InlineData(EmailKind.Reminder, EmailKinds.Normal)]
    public void Codes_and_account_links_go_first(EmailKind kind, int priority) =>
        OutboxEmail.Queue(null, kind, _content, _now).Priority.Should().Be(priority);

    [Fact]
    public void A_sent_email_keeps_no_content()
    {
        var email = OutboxEmail.Queue(null, EmailKind.AppointmentCode, _content, _now);

        email.MarkSent("re_123", _now.AddSeconds(1));

        email.Status.Should().Be(OutboxStatus.Sent);
        email.SentUtc.Should().Be(_now.AddSeconds(1));
        email.ProviderMessageId.Should().Be("re_123");
        email.Content.Should().BeNull("a sent code or link must not stay readable");
        (email.ToAddress, email.Subject, email.TextBody, email.HtmlBody, email.ReplyTo, email.SenderName).Should().Be((null, null, null, null, null, null));
        email.IsDue(_now.AddDays(1)).Should().BeFalse();
    }

    [Fact]
    public void A_temporary_failure_is_retried_after_a_growing_wait()
    {
        var email = OutboxEmail.Queue(null, EmailKind.Confirmation, _content, _now);
        var waits = new List<TimeSpan>();
        var now = _now;

        for (var attempt = 1; attempt < OutboxEmail.MaxAttempts; attempt++)
        {
            email.MarkFailed("Resend answered 503.", isTransient: true, now);
            waits.Add(email.NextAttemptUtc - now);
            email.IsDue(now).Should().BeFalse();
            now = email.NextAttemptUtc;
            email.IsDue(now).Should().BeTrue();
        }

        waits.Should().BeInAscendingOrder().And.HaveCount(OutboxEmail.MaxAttempts - 1);
        waits[0].Should().Be(TimeSpan.FromMinutes(1));
        email.Status.Should().Be(OutboxStatus.Pending);
        email.Content.Should().NotBeNull();

        email.MarkFailed("Resend answered 503.", isTransient: true, now);

        email.Status.Should().Be(OutboxStatus.Failed, "the last try gives up");
        email.Attempts.Should().Be(OutboxEmail.MaxAttempts);
        email.LastError.Should().Be("Resend answered 503.");
        email.Content.Should().BeNull();
    }

    [Fact]
    public void A_refused_email_is_not_retried()
    {
        var email = OutboxEmail.Queue(null, EmailKind.Confirmation, _content, _now);

        email.MarkFailed("Resend answered 422 (validation_error).", isTransient: false, _now);

        email.Status.Should().Be(OutboxStatus.Failed);
        email.Content.Should().BeNull();
    }

    [Fact]
    public void An_email_that_would_be_too_late_after_the_wait_expires_instead()
    {
        var email = OutboxEmail.Queue(null, EmailKind.AppointmentCode, _content, _now, sendBefore: _now.AddMinutes(10));

        email.MarkFailed("Resend could not be reached.", isTransient: true, _now);
        email.MarkFailed("Resend could not be reached.", isTransient: true, _now.AddMinutes(1));

        email.Status.Should().Be(OutboxStatus.Pending, "the second wait (5 minutes) still ends before the hold");
        email.MarkFailed("Resend could not be reached.", isTransient: true, _now.AddMinutes(6));
        email.Status.Should().Be(OutboxStatus.Expired, "15 more minutes would be after the code stopped working");
        email.Content.Should().BeNull();
    }

    [Fact]
    public void A_stale_email_can_be_expired_and_a_finished_one_not_changed_again()
    {
        var email = OutboxEmail.Queue(null, EmailKind.Reminder, _content, _now, sendBefore: _now.AddHours(1));

        email.IsStale(_now.AddMinutes(59)).Should().BeFalse();
        email.IsStale(_now.AddHours(1)).Should().BeTrue();
        email.Expire(_now.AddHours(1));

        email.Status.Should().Be(OutboxStatus.Expired);
        var again = () => email.MarkSent(null, _now.AddHours(2));
        again.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Long_subjects_and_sender_names_are_cut_to_fit()
    {
        var email = OutboxEmail.Queue(null, EmailKind.ContactMessage, _content with { Subject = new string('s', 400), SenderName = new string('n', 200) }, _now);

        email.Subject.Should().HaveLength(OutboxEmail.MaxSubjectLength);
        email.SenderName.Should().HaveLength(OutboxEmail.MaxSenderNameLength);
    }
}
