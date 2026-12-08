using EllieAppointment.Application.Email;

namespace EllieAppointment.Web.Background;

/// <summary>
/// Sends queued emails: at once when one is queued in this instance, and otherwise every
/// <see cref="PollInterval"/> for retries and emails queued elsewhere. Unlike the periodic jobs it starts without a
/// delay, because a customer may be waiting for a code. Turned off with <c>Jobs:Enabled = false</c>.
/// </summary>
public sealed class EmailOutboxJob(
    IServiceScopeFactory scopeFactory,
    OutboxSignal signal,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<EmailOutboxJob> logger) : BackgroundService
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _errorPause = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue(PeriodicJob.EnabledKey, true))
        {
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var moreDue = await SendDueAsync(stoppingToken);
                if (!moreDue)
                {
                    await signal.WaitAsync(PollInterval, timeProvider, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <returns>True when a full batch went out, so more may be due straight away.</returns>
    private async Task<bool> SendDueAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().SendDueAsync(cancellationToken);
            if (result.Failed + result.Expired > 0)
            {
                logger.LogWarning("Emails: {Sent} sent, {Failed} failed, {Expired} too late to send", result.Sent, result.Failed, result.Expired);
            }

            return result.Total >= OutboxDispatcher.BatchSize;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Sending queued emails failed");
            await Task.Delay(_errorPause, timeProvider, cancellationToken);
            return false;
        }
    }
}
