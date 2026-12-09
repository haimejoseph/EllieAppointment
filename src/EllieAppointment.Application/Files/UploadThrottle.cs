namespace EllieAppointment.Application.Files;

/// <summary>
/// Limits how many uploads one client makes in a rolling minute. Uploads in the admin area travel over the
/// interactive connection, not as form posts, so the request rate limits never see them. One instance for the app;
/// the count is kept per client, so one client's uploads never use up another's.
/// </summary>
public sealed class UploadThrottle(int uploadsPerMinute, TimeProvider timeProvider)
{
    private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _recent = [];
    private readonly Lock _lock = new();

    /// <returns>True, counting the upload, when the client is still under its limit.</returns>
    public bool TryAcquire(Guid clientId)
    {
        var now = timeProvider.GetUtcNow();
        lock (_lock)
        {
            // Forget clients that have been quiet for a minute, so the dictionary stays small.
            foreach (var quiet in _recent.Where(entry => entry.Value.Peek() <= now - _window).Select(entry => entry.Key).ToList())
            {
                var times = _recent[quiet];
                while (times.Count > 0 && times.Peek() <= now - _window)
                {
                    times.Dequeue();
                }

                if (times.Count == 0)
                {
                    _recent.Remove(quiet);
                }
            }

            if (!_recent.TryGetValue(clientId, out var uploads))
            {
                uploads = new Queue<DateTimeOffset>();
                _recent[clientId] = uploads;
            }

            if (uploads.Count >= uploadsPerMinute)
            {
                return false;
            }

            uploads.Enqueue(now);
            return true;
        }
    }
}
