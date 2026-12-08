using EllieAppointment.Application.Appointments;

namespace EllieAppointment.Application.Tests.Appointments;

public sealed class RetentionHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(12, 2025, 12, 7)]
    [InlineData(3, 2026, 9, 7)]
    [InlineData(0, 2026, 11, 7)]
    public async Task Requests_are_kept_for_the_configured_months_and_at_least_one(int months, int year, int month, int day)
    {
        var store = new RecordingStore();

        await new RetentionHandler(store, new RetentionSettings(months), new FixedTimeProvider(_now)).PurgeAsync(TestContext.Current.CancellationToken);

        store.CreatedBefore.Should().Be(new DateTimeOffset(year, month, day, 2, 0, 0, TimeSpan.Zero));
    }

    private sealed class RecordingStore : IRetentionStore
    {
        public DateTimeOffset? CreatedBefore { get; private set; }

        public Task<PurgedRequests> PurgeUnfinishedAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
        {
            CreatedBefore = createdBefore;
            return Task.FromResult(new PurgedRequests(0, 0));
        }
    }
}
