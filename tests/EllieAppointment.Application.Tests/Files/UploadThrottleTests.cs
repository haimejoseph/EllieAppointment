using EllieAppointment.Application.Files;

namespace EllieAppointment.Application.Tests.Files;

public sealed class UploadThrottleTests
{
    private readonly MovableTime _time = new(new DateTimeOffset(2026, 12, 9, 2, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Each_client_has_its_own_budget_per_rolling_minute()
    {
        var throttle = new UploadThrottle(2, _time);
        var clientA = Guid.CreateVersion7();
        var clientB = Guid.CreateVersion7();

        throttle.TryAcquire(clientA).Should().BeTrue();
        _time.Advance(TimeSpan.FromSeconds(30));
        throttle.TryAcquire(clientA).Should().BeTrue();
        throttle.TryAcquire(clientA).Should().BeFalse();
        throttle.TryAcquire(clientB).Should().BeTrue("another client's uploads do not count");

        _time.Advance(TimeSpan.FromSeconds(30));
        throttle.TryAcquire(clientA).Should().BeTrue("the first upload is a minute old");
        throttle.TryAcquire(clientA).Should().BeFalse();
    }

    private sealed class MovableTime(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
