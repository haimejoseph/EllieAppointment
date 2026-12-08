using EllieAppointment.Application.Accounts;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Email;

/// <param name="DailyWarningAt">
/// How many emails in one day (UTC, the provider's day) trigger a warning to the super-admins. Resend's free tier
/// allows 100 a day; past that, customers stop getting their codes.
/// </param>
public sealed record EmailLimits(int DailyWarningAt = 80);

/// <param name="Sent">Accepted by the provider.</param>
/// <param name="Failed">Failed this time, whether it will be tried again or not.</param>
/// <param name="Expired">Too late to send.</param>
public sealed record DispatchResult(int Sent, int Failed, int Expired)
{
    public int Total => Sent + Failed + Expired;
}

/// <summary>
/// Sends the emails that are due, most urgent first, through the provider, and records each outcome. When the
/// day's count reaches <see cref="EmailLimits.DailyWarningAt"/>, the super-admins get one warning that day.
/// Runs in the background worker, for every client.
/// </summary>
public sealed class OutboxDispatcher(IOutboxStore store, IEmailSender sender, IAdminAccounts accounts, EmailLimits limits, TimeProvider timeProvider)
{
    public const int BatchSize = 50;

    /// <summary>Sends up to <see cref="BatchSize"/> due emails; the worker calls again while there is more.</summary>
    public async Task<DispatchResult> SendDueAsync(CancellationToken cancellationToken)
    {
        var (sent, failed, expired) = (0, 0, 0);
        for (var count = 0; count < BatchSize; count++)
        {
            var processed = await store.ProcessNextAsync(timeProvider.GetUtcNow(), async email =>
            {
                switch (await SendAsync(email, cancellationToken))
                {
                    case OutboxStatus.Sent:
                        sent++;
                        break;
                    case OutboxStatus.Expired:
                        expired++;
                        break;
                    default:
                        failed++;
                        break;
                }
            }, cancellationToken);
            if (!processed)
            {
                break;
            }
        }

        if (sent > 0)
        {
            await WarnIfNearLimitAsync(cancellationToken);
        }

        return new DispatchResult(sent, failed, expired);
    }

    public async Task<OutboxSummary> SummarizeAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return new OutboxSummary(
            await store.CountSentSinceAsync(DayStart(now), cancellationToken),
            await store.CountWaitingAsync(cancellationToken),
            await store.CountFailedSinceAsync(now.AddDays(-7), cancellationToken),
            limits.DailyWarningAt);
    }

    /// <returns>What happened to the email; <see cref="OutboxStatus.Pending"/> when it will be tried again.</returns>
    private async Task<OutboxStatus> SendAsync(OutboxEmail email, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (email.IsStale(now) || email.Content is not { } content)
        {
            email.Expire(now);
            return email.Status;
        }

        EmailSendResult result;
        try
        {
            var message = new EmailMessage(content.ToAddress, content.Subject, content.TextBody, content.HtmlBody, content.ReplyTo, content.SenderName)
            {
                IdempotencyKey = email.Id.ToString(),
            };
            result = await sender.SendAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A bug or an address the message refuses must not stop the queue; only the type is kept, never the content.
            result = EmailSendResult.Failed($"Unexpected {exception.GetType().Name}.", isTransient: exception is not ArgumentException);
        }

        now = timeProvider.GetUtcNow();
        if (result.Succeeded)
        {
            email.MarkSent(result.ProviderMessageId, now);
        }
        else
        {
            email.MarkFailed(result.Error ?? "Not sent.", result.IsTransient, now);
        }

        return email.Status;
    }

    private async Task WarnIfNearLimitAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var dayStart = DayStart(now);
        var sentToday = await store.CountSentSinceAsync(dayStart, cancellationToken);
        if (sentToday < limits.DailyWarningAt || await store.AnyQueuedSinceAsync(EmailKind.DailyLimitWarning, dayStart, cancellationToken))
        {
            return;
        }

        var content = new EmailContent()
            .Paragraph($"{sentToday} emails have been sent today (UTC), and the warning level is {limits.DailyWarningAt}.")
            .Paragraph("Resend's free plan allows 100 emails a day. Once they are used, customers stop getting their appointment codes "
                + "until the day ends (midnight UTC, 8 in the morning in Manila). Codes are sent before other emails.")
            .Paragraph("If this happens often, consider a paid Resend plan.");
        foreach (var address in await accounts.ListSuperAdminEmailsAsync(cancellationToken))
        {
            var message = content.ToMessage(address, $"Email warning: {sentToday} sent today");
            await store.AddAsync(
                OutboxEmail.Queue(null, EmailKind.DailyLimitWarning, new OutboxContent(message.To, message.Subject, message.TextBody, message.HtmlBody, null, null), now),
                cancellationToken);
        }
    }

    private static DateTimeOffset DayStart(DateTimeOffset now) => new(now.UtcDateTime.Date, TimeSpan.Zero);
}
