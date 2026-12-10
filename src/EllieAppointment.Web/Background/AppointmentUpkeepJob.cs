using System.Security.Claims;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Web.Clients;

namespace EllieAppointment.Web.Background;

/// <summary>
/// Every five minutes: expires stale holds and completes past appointments for all clients, then sends each client's
/// reminders and "request not completed" notices in a scope working as that client, so its data goes through the
/// client's own access (row-level security) as on its site. One client's failure does not stop the others.
/// </summary>
public sealed class AppointmentUpkeepJob(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider timeProvider, ILogger<AppointmentUpkeepJob> logger)
    : PeriodicJob(scopeFactory, configuration, timeProvider, logger)
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ILogger<AppointmentUpkeepJob> _logger = logger;

    protected override TimeSpan Interval => TimeSpan.FromMinutes(5);

    protected override string Name => "The appointment upkeep";

    protected override async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var upkeep = services.GetRequiredService<AppointmentUpkeepHandler>();
        var result = await upkeep.RunAsync(cancellationToken);
        if (result.Completed > 0)
        {
            _logger.LogInformation("Marked {Count} past appointments completed", result.Completed);
        }

        foreach (var client in await upkeep.ClientsWithNoticesDueAsync(cancellationToken))
        {
            try
            {
                await SendNoticesAsync(client, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "Sending reminders and notices failed for client {ClientId}", client.ClientId);
            }
        }
    }

    /// <summary>One client's reminders and notices, in a scope working as that client.</summary>
    public async Task SendNoticesAsync(ClientWithNotices client, CancellationToken cancellationToken)
    {
        using var logScope = ClientLogging.Push(client.ClientId);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var isActive = client.Status == ClientStatus.Active;
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(client.ClientId, isActive), new ClaimsPrincipal());
        var sent = await scope.ServiceProvider.GetRequiredService<AppointmentNoticesHandler>().SendDueAsync(client.Status, cancellationToken);
        if (sent.Reminders + sent.ExpiryNotices > 0)
        {
            _logger.LogInformation("Queued {Reminders} reminders and {Notices} request notices for client {ClientId}", sent.Reminders, sent.ExpiryNotices, client.ClientId);
        }
    }
}
