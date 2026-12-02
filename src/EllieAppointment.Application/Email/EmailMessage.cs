using System.Net.Mail;

namespace EllieAppointment.Application.Email;

/// <summary>
/// One email to one recipient. Build it with <see cref="EmailContent"/>, which HTML-encodes every value, so a name or
/// message typed by a client or customer can never become markup in <see cref="HtmlBody"/>.
/// </summary>
public sealed record EmailMessage
{
    public EmailMessage(string to, string subject, string textBody, string htmlBody, string? replyTo = null)
    {
        To = EnsureAddress(to, nameof(to));
        Subject = string.IsNullOrWhiteSpace(subject)
            ? throw new ArgumentException("An email needs a subject.", nameof(subject))
            : subject.Trim();
        TextBody = textBody;
        HtmlBody = htmlBody;
        ReplyTo = replyTo is null ? null : EnsureAddress(replyTo, nameof(replyTo));
    }

    public string To { get; }

    public string Subject { get; }

    public string TextBody { get; }

    public string HtmlBody { get; }

    public string? ReplyTo { get; }

    private static string EnsureAddress(string address, string parameterName) =>
        MailAddress.TryCreate(address?.Trim(), out var parsed) && parsed.DisplayName.Length == 0
            ? parsed.Address
            : throw new ArgumentException($"'{address}' is not an email address.", parameterName);
}
