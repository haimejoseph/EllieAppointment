namespace EllieAppointment.Application.Email;

/// <summary>
/// Hands an email to the provider now. Only <see cref="OutboxDispatcher"/> calls it: everything else queues through
/// <see cref="IEmailOutbox"/>, so a failure is retried instead of lost. A failed send is a normal outcome and is
/// returned, not thrown.
/// </summary>
public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <param name="Succeeded">True when the provider accepted the email.</param>
/// <param name="ProviderMessageId">The provider's ID for the email, when it gives one.</param>
/// <param name="Error">Why it failed, without the recipient or content.</param>
/// <param name="IsTransient">True when trying again later may work (rate limit, outage, network error).</param>
public sealed record EmailSendResult(bool Succeeded, string? ProviderMessageId = null, string? Error = null, bool IsTransient = false)
{
    public static EmailSendResult Sent(string? providerMessageId) => new(true, providerMessageId);

    public static EmailSendResult Failed(string error, bool isTransient) => new(false, Error: error, IsTransient: isTransient);
}
