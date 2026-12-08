namespace EllieAppointment.Web.Background;

/// <summary>
/// Runs a piece of work a minute after start and then at a fixed interval, each run in its own scope. A failed run
/// is logged and retried at the next tick; it never stops the app. Turned off with <c>Jobs:Enabled = false</c> (tests).
/// </summary>
public abstract class PeriodicJob(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider timeProvider, ILogger logger) : BackgroundService
{
    public const string EnabledKey = "Jobs:Enabled";

    private static readonly TimeSpan _startDelay = TimeSpan.FromMinutes(1);

    protected abstract TimeSpan Interval { get; }

    /// <summary>For the log: "The overdue client check".</summary>
    protected abstract string Name { get; }

    protected abstract Task RunAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue(EnabledKey, true))
        {
            return;
        }

        try
        {
            await Task.Delay(_startDelay, timeProvider, stoppingToken);
            using var timer = new PeriodicTimer(Interval, timeProvider);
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
            await RunAsync(scope.ServiceProvider, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "{Job} failed", Name);
        }
    }
}
