using EllieAppointment.Application.Appointments;

namespace EllieAppointment.Web.Background;

/// <summary>Deletes unfinished requests and inquiries past the retention period, and old outbox records, every six hours.</summary>
public sealed class RetentionJob(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider timeProvider, ILogger<RetentionJob> logger)
    : PeriodicJob(scopeFactory, configuration, timeProvider, logger)
{
    private readonly ILogger<RetentionJob> _logger = logger;

    protected override TimeSpan Interval => TimeSpan.FromHours(6);

    protected override string Name => "The retention purge";

    protected override async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var handler = services.GetRequiredService<RetentionHandler>();
        var purged = await handler.PurgeAsync(cancellationToken);
        await handler.PurgeFinishedEmailsAsync(cancellationToken);
        if (purged.Appointments + purged.Inquiries > 0)
        {
            _logger.LogInformation("Deleted {Appointments} unfinished requests and {Inquiries} inquiries past the retention period", purged.Appointments, purged.Inquiries);
        }
    }
}
