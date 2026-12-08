using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Tests.Email;
using EllieAppointment.Domain.Email;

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

        await new RetentionHandler(store, new FakeOutboxStore(), new RetentionSettings(months), new FixedTimeProvider(_now)).PurgeAsync(TestContext.Current.CancellationToken);

        store.CreatedBefore.Should().Be(new DateTimeOffset(year, month, day, 2, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Finished_emails_are_kept_for_30_days_and_waiting_ones_always()
    {
        var outbox = new FakeOutboxStore();
        var content = new OutboxContent("ana@example.com", "Subject", "Text", "<p>Html</p>", null, null);
        var old = OutboxEmail.Queue(null, EmailKind.Confirmation, content, _now.AddDays(-31));
        old.MarkSent(null, _now.AddDays(-31));
        var recent = OutboxEmail.Queue(null, EmailKind.Confirmation, content, _now.AddDays(-29));
        recent.MarkSent(null, _now.AddDays(-29));
        var waiting = OutboxEmail.Queue(null, EmailKind.Confirmation, content, _now.AddDays(-40));
        outbox.Emails.AddRange([old, recent, waiting]);

        var deleted = await new RetentionHandler(new RecordingStore(), outbox, new RetentionSettings(), new FixedTimeProvider(_now)).PurgeFinishedEmailsAsync(TestContext.Current.CancellationToken);

        deleted.Should().Be(1);
        outbox.Emails.Should().Equal(recent, waiting);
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
