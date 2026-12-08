using EllieAppointment.Application.Email;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests;

/// <summary>
/// Sends queued emails before the request that queued them returns, through the real outbox table and dispatcher,
/// so a test sees its email in <see cref="FakeEmailSender"/> straight away. One run at a time: a run in progress for
/// another test may hold this test's email, and waiting for it means the email is sent when this run starts.
/// </summary>
public sealed class InlineOutboxSignal(IServiceScopeFactory scopeFactory) : IOutboxSignal
{
    private static readonly SemaphoreSlim _oneRunAtATime = new(1, 1);

    public async Task EmailQueuedAsync(CancellationToken cancellationToken)
    {
        await _oneRunAtATime.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
            while ((await dispatcher.SendDueAsync(cancellationToken)).Total > 0)
            {
            }
        }
        finally
        {
            _oneRunAtATime.Release();
        }
    }
}
