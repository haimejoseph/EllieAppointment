namespace EllieAppointment.Domain.Email;

/// <summary>What an email is for. It decides the sending order (<see cref="EmailKinds.Priority"/>).</summary>
public enum EmailKind
{
    /// <summary>The one-time code a customer is waiting for on the appointment page.</summary>
    AppointmentCode,

    /// <summary>A password or invite link an admin is waiting for.</summary>
    AccountLink,

    /// <summary>The super-admin's warning that the day's email allowance is nearly used.</summary>
    DailyLimitWarning,

    Confirmation,
    NewAppointmentAlert,
    Changed,
    ChangeAlert,
    Cancelled,
    CancellationAlert,
    Reminder,

    /// <summary>A request whose code was never entered: the time was released.</summary>
    RequestExpired,

    ContactMessage,

    /// <summary>A notice about an admin account, such as a reset authenticator.</summary>
    AccountNotice,

    OverdueClients,
}

public static class EmailKinds
{
    public const int Urgent = 0;
    public const int Normal = 1;

    /// <summary>
    /// Lower goes first. Someone is waiting on a screen for codes and account links, and the daily limit warning
    /// matters most when the allowance is short, so those go ahead of everything else.
    /// </summary>
    public static int Priority(EmailKind kind) =>
        kind is EmailKind.AppointmentCode or EmailKind.AccountLink or EmailKind.DailyLimitWarning ? Urgent : Normal;
}

public enum OutboxStatus
{
    Pending,
    Sent,

    /// <summary>The provider refused it for good, or every retry failed.</summary>
    Failed,

    /// <summary>Not sent in time to be of use (a code after its hold, a reminder after the start).</summary>
    Expired,
}

/// <summary>
/// One email waiting to be sent, or the record that it was. Emails are queued here and sent by a background worker,
/// so a provider outage delays them instead of losing them: a temporary failure is retried after a growing wait, up
/// to <see cref="MaxAttempts"/> tries.
/// <para>
/// The content can hold a working code or private link, so once the email is finished (sent, failed, or expired)
/// the recipient, subject, and bodies are wiped; only what it was, for which client, and what happened stay.
/// </para>
/// <para>
/// The ID doubles as the provider's idempotency key, so an email sent just before a crash, and so tried again, is
/// not delivered twice.
/// </para>
/// </summary>
public sealed class OutboxEmail
{
    public const int MaxAttempts = 8;
    public const int MaxErrorLength = 300;
    public const int MaxSubjectLength = 300;
    public const int MaxSenderNameLength = 100;

    /// <summary>The wait after each failed try; the last one repeats.</summary>
    private static readonly TimeSpan[] _retryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(3),
        TimeSpan.FromHours(6),
        TimeSpan.FromHours(12),
    ];

    private OutboxEmail()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The client it was sent for, or null for product emails (admin accounts, super-admin notices).</summary>
    public Guid? ClientId { get; private set; }

    public EmailKind Kind { get; private set; }

    public int Priority { get; private set; }

    public OutboxStatus Status { get; private set; }

    /// <summary>Wiped when finished, like the rest of the content.</summary>
    public string? ToAddress { get; private set; }

    /// <summary>Shown as the sender's name, with the product's own address; null for the product's name.</summary>
    public string? SenderName { get; private set; }

    public string? ReplyTo { get; private set; }

    public string? Subject { get; private set; }

    public string? TextBody { get; private set; }

    public string? HtmlBody { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>When the next try may happen.</summary>
    public DateTimeOffset NextAttemptUtc { get; private set; }

    /// <summary>After this the email is no use and is not sent; null when it never goes stale.</summary>
    public DateTimeOffset? SendBeforeUtc { get; private set; }

    public int Attempts { get; private set; }

    /// <summary>The last failure, without the recipient or content.</summary>
    public string? LastError { get; private set; }

    public DateTimeOffset? SentUtc { get; private set; }

    public string? ProviderMessageId { get; private set; }

    public DateTimeOffset? FinishedUtc { get; private set; }

    public static OutboxEmail Queue(Guid? clientId, EmailKind kind, OutboxContent content, DateTimeOffset now, DateTimeOffset? sendBefore = null)
    {
        if (string.IsNullOrWhiteSpace(content.ToAddress) || string.IsNullOrWhiteSpace(content.Subject))
        {
            throw new ArgumentException("An email needs a recipient and a subject.", nameof(content));
        }

        return new OutboxEmail
        {
            Id = Guid.CreateVersion7(now),
            ClientId = clientId,
            Kind = kind,
            Priority = EmailKinds.Priority(kind),
            Status = OutboxStatus.Pending,
            ToAddress = content.ToAddress,
            SenderName = content.SenderName is { } name ? Truncate(name, MaxSenderNameLength) : null,
            ReplyTo = content.ReplyTo,
            Subject = Truncate(content.Subject, MaxSubjectLength),
            TextBody = content.TextBody,
            HtmlBody = content.HtmlBody,
            CreatedUtc = now.ToUniversalTime(),
            NextAttemptUtc = now.ToUniversalTime(),
            SendBeforeUtc = sendBefore?.ToUniversalTime(),
        };
    }

    /// <returns>The content while the email is pending; null once it is finished and wiped.</returns>
    public OutboxContent? Content => ToAddress is null
        ? null
        : new OutboxContent(ToAddress, Subject!, TextBody!, HtmlBody!, ReplyTo, SenderName);

    public bool IsDue(DateTimeOffset now) => Status == OutboxStatus.Pending && NextAttemptUtc <= now;

    /// <summary>Whether it is too late to be of use; then <see cref="Expire"/> rather than sending it.</summary>
    public bool IsStale(DateTimeOffset now) => SendBeforeUtc <= now;

    public void MarkSent(string? providerMessageId, DateTimeOffset now)
    {
        EnsurePending();
        Attempts++;
        SentUtc = now.ToUniversalTime();
        ProviderMessageId = providerMessageId is { Length: > 0 } id ? Truncate(id, 100) : null;
        Finish(OutboxStatus.Sent, now);
    }

    /// <summary>
    /// A failed try. A temporary failure is tried again after a growing wait, unless that was the last try or the
    /// email would be stale by then; anything else fails it for good.
    /// </summary>
    public void MarkFailed(string error, bool isTransient, DateTimeOffset now)
    {
        EnsurePending();
        Attempts++;
        LastError = Truncate(error, MaxErrorLength);
        var next = now + _retryDelays[Math.Min(Attempts, _retryDelays.Length) - 1];
        if (!isTransient || Attempts >= MaxAttempts)
        {
            Finish(OutboxStatus.Failed, now);
        }
        else if (IsStale(next))
        {
            Finish(OutboxStatus.Expired, now);
        }
        else
        {
            NextAttemptUtc = next.ToUniversalTime();
        }
    }

    public void Expire(DateTimeOffset now)
    {
        EnsurePending();
        Finish(OutboxStatus.Expired, now);
    }

    private void EnsurePending()
    {
        if (Status != OutboxStatus.Pending)
        {
            throw new InvalidOperationException($"The email is already {Status}.");
        }
    }

    private void Finish(OutboxStatus status, DateTimeOffset now)
    {
        Status = status;
        FinishedUtc = now.ToUniversalTime();
        ToAddress = null;
        SenderName = null;
        ReplyTo = null;
        Subject = null;
        TextBody = null;
        HtmlBody = null;
    }

    private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];
}

/// <summary>An email's content as the outbox keeps it until it is sent.</summary>
public sealed record OutboxContent(string ToAddress, string Subject, string TextBody, string HtmlBody, string? ReplyTo, string? SenderName);
