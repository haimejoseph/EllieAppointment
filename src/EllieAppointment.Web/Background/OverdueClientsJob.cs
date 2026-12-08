using EllieAppointment.Application.SuperAdmin;

namespace EllieAppointment.Web.Background;

/// <summary>
/// Runs the overdue check every hour. Hourly rather than daily, so a restart never skips a day; the check flags each
/// client only once.
/// </summary>
public sealed class OverdueClientsJob(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider timeProvider, ILogger<OverdueClientsJob> logger)
    : PeriodicJob(scopeFactory, configuration, timeProvider, logger)
{
    private readonly ILogger<OverdueClientsJob> _logger = logger;

    protected override TimeSpan Interval => TimeSpan.FromHours(1);

    protected override string Name => "The overdue client check";

    protected override async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var flagged = await services.GetRequiredService<OverdueClientsHandler>().FlagAsync(cancellationToken);
        if (flagged.Count > 0)
        {
            _logger.LogInformation("Flagged {Count} overdue clients", flagged.Count);
        }
    }
}
