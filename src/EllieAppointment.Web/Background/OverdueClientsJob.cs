using EllieAppointment.Application.SuperAdmin;

namespace EllieAppointment.Web.Background;

/// <summary>
/// Runs the overdue check shortly after start and then every hour. Hourly rather than daily, so a restart never
/// skips a day; the check flags each client only once. Turned off with <c>Jobs:Enabled = false</c> (tests).
/// </summary>
public sealed class OverdueClientsJob(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<OverdueClientsJob> logger) : BackgroundService
{
    public const string EnabledKey = "Jobs:Enabled";

    private static readonly TimeSpan _startDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue(EnabledKey, true))
        {
            return;
        }

        try
        {
            await Task.Delay(_startDelay, timeProvider, stoppingToken);
            using var timer = new PeriodicTimer(_interval, timeProvider);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var flagged = await scope.ServiceProvider.GetRequiredService<OverdueClientsHandler>().FlagAsync(cancellationToken);
            if (flagged.Count > 0)
            {
                logger.LogInformation("Flagged {Count} overdue clients", flagged.Count);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed run is retried at the next tick; the job must not stop the app.
            logger.LogError(exception, "The overdue client check failed");
        }
    }
}
