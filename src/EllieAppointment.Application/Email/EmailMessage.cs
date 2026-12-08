using System.Net.Mail;

namespace EllieAppointment.Application.Email;

/// <summary>
/// One email to one recipient. Build it with <see cref="EmailContent"/>, which HTML-encodes every value, so a name or
/// message typed by a client or customer can never become markup in <see cref="HtmlBody"/>.
/// It is sent from the product's address (<c>Email:From</c>); <see cref="SenderName"/> only changes the name shown,
/// because sending from a client's own domain would need its SPF and DKIM records.
/// </summary>
public sealed record EmailMessage
{
    public const int MaxSenderNameLength = 100;

    public EmailMessage(string to, string subject, string textBody, string htmlBody, string? replyTo = null, string? senderName = null)
    {
        To = EnsureAddress(to, nameof(to));
        Subject = string.IsNullOrWhiteSpace(subject)
            ? throw new ArgumentException("An email needs a subject.", nameof(subject))
            : subject.Trim();
        TextBody = textBody;
        HtmlBody = htmlBody;
        ReplyTo = replyTo is null ? null : EnsureAddress(replyTo, nameof(replyTo));
        SenderName = CleanName(senderName);
    }

    public string To { get; }

    public string Subject { get; }

    public string TextBody { get; }

    public string HtmlBody { get; }

    public string? ReplyTo { get; }

    /// <summary>The name shown as the sender, such as the business's; null for the product's own name.</summary>
    public string? SenderName { get; }

    /// <summary>
    /// The same key for every try of one email, so the provider delivers it once even when a try is repeated
    /// after a crash. Set by the outbox.
    /// </summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>
    /// Keeps letters, digits, spaces, and plain punctuation, so a business name cannot break the From header
    /// (quotes, angle brackets, commas, line breaks).
    /// </summary>
    private static string? CleanName(string? name)
    {
        if (name is null)
        {
            return null;
        }

        var kept = new string(name.Where(character => char.IsLetterOrDigit(character) || character is ' ' or '.' or '-' or '\'' or '&' or '(' or ')').ToArray());
        var cleaned = string.Join(' ', kept.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length == 0)
        {
            return null;
        }

        return cleaned.Length <= MaxSenderNameLength ? cleaned : cleaned[..MaxSenderNameLength].TrimEnd();
    }

    private static string EnsureAddress(string address, string parameterName) =>
        MailAddress.TryCreate(address?.Trim(), out var parsed) && parsed.DisplayName.Length == 0
            ? parsed.Address
            : throw new ArgumentException($"'{address}' is not an email address.", parameterName);
}
