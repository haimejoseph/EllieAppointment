using System.Threading.Channels;
using EllieAppointment.Application.Email;

namespace EllieAppointment.Web.Background;

/// <summary>
/// Wakes <see cref="EmailOutboxJob"/> in this app instance. Several emails queued at once give one wake-up; the
/// worker then sends everything due. Other instances find the emails at their next poll.
/// </summary>
public sealed class OutboxSignal : IOutboxSignal
{
    private readonly Channel<bool> _wakeUps = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public Task EmailQueuedAsync(CancellationToken cancellationToken)
    {
        _wakeUps.Writer.TryWrite(true);
        return Task.CompletedTask;
    }

    /// <summary>Waits until an email is queued or <paramref name="timeout"/> passes.</summary>
    public async Task WaitAsync(TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            await _wakeUps.Reader.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }
}
