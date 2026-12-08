using EllieAppointment.Domain.Email;
using EllieAppointment.Infrastructure.Email;
using EllieAppointment.Infrastructure.Tests.Persistence;
using EllieAppointment.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Email;

/// <summary>
/// The outbox on the real database. The table is shared by every client, so each test uses its own database:
/// another test's emails would otherwise be "due" here.
/// </summary>
public sealed class OutboxStoreTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 2, 0, 0, TimeSpan.Zero);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_most_urgent_due_email_is_processed_first_and_its_outcome_saved()
    {
        await using var data = await NewDatabaseAsync();
        var store = new OutboxStore(data.SystemFactory);
        var later = Email("later@example.com", EmailKind.Confirmation, _now.AddMinutes(1));
        var confirmation = Email("first@example.com", EmailKind.Confirmation, _now);
        var code = Email("code@example.com", EmailKind.AppointmentCode, _now.AddSeconds(30));
        foreach (var email in new[] { later, confirmation, code })
        {
            await store.AddAsync(email, _cancellationToken);
        }

        var order = new List<string>();
        while (await store.ProcessNextAsync(_now.AddSeconds(30), email =>
        {
            order.Add(email.Content!.ToAddress);
            email.MarkSent($"re_{order.Count}", _now.AddSeconds(31));
            return Task.CompletedTask;
        }, _cancellationToken))
        {
        }

        order.Should().Equal("code@example.com", "first@example.com");
        await using var check = await data.SystemAsync(_cancellationToken);
        var saved = await check.OutboxEmails.SingleAsync(email => email.Id == code.Id, _cancellationToken);
        saved.Status.Should().Be(OutboxStatus.Sent);
        saved.ProviderMessageId.Should().Be("re_1");
        saved.Content.Should().BeNull();
        (await store.CountSentSinceAsync(_now, _cancellationToken)).Should().Be(2);
        (await store.CountWaitingAsync(_cancellationToken)).Should().Be(1, "the later one is not due yet");
    }

    [Fact]
    public async Task Two_workers_never_process_the_same_email()
    {
        await using var data = await NewDatabaseAsync();
        var store = new OutboxStore(data.SystemFactory);
        for (var count = 0; count < 20; count++)
        {
            await store.AddAsync(Email($"person{count}@example.com", EmailKind.Confirmation, _now), _cancellationToken);
        }

        var processed = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        async Task WorkAsync()
        {
            while (await store.ProcessNextAsync(_now, async email =>
            {
                processed.Add(email.Id);
                await Task.Delay(10, _cancellationToken);
                email.MarkSent(null, _now);
            }, _cancellationToken))
            {
            }
        }

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(WorkAsync, _cancellationToken)));

        processed.Should().HaveCount(20).And.OnlyHaveUniqueItems();
        (await store.CountSentSinceAsync(_now, _cancellationToken)).Should().Be(20);
    }

    [Fact]
    public async Task A_crash_while_sending_leaves_the_email_waiting_for_the_next_try()
    {
        await using var data = await NewDatabaseAsync();
        var store = new OutboxStore(data.SystemFactory);
        var email = Email("ana@example.com", EmailKind.Confirmation, _now);
        await store.AddAsync(email, _cancellationToken);

        var crash = () => store.ProcessNextAsync(_now, _ => throw new InvalidOperationException("The app stopped."), _cancellationToken);
        await crash.Should().ThrowAsync<InvalidOperationException>();

        Guid? retried = null;
        (await store.ProcessNextAsync(_now, row =>
        {
            retried = row.Id;
            row.MarkSent(null, _now);
            return Task.CompletedTask;
        }, _cancellationToken)).Should().BeTrue();
        retried.Should().Be(email.Id);
    }

    [Fact]
    public async Task Finished_emails_are_deleted_after_a_while_and_waiting_ones_kept()
    {
        await using var data = await NewDatabaseAsync();
        var store = new OutboxStore(data.SystemFactory);
        var old = Email("old@example.com", EmailKind.Confirmation, _now.AddDays(-40));
        old.MarkSent(null, _now.AddDays(-40));
        var failed = Email("failed@example.com", EmailKind.Confirmation, _now.AddDays(-2));
        failed.MarkFailed("Resend answered 422 (validation_error).", isTransient: false, _now.AddDays(-2));
        var waiting = Email("waiting@example.com", EmailKind.Confirmation, _now.AddDays(-40));
        foreach (var email in new[] { old, failed, waiting })
        {
            await store.AddAsync(email, _cancellationToken);
        }

        (await store.CountFailedSinceAsync(_now.AddDays(-7), _cancellationToken)).Should().Be(1);
        (await store.DeleteFinishedBeforeAsync(_now.AddDays(-30), _cancellationToken)).Should().Be(1);

        await using var check = await data.SystemAsync(_cancellationToken);
        (await check.OutboxEmails.Select(email => email.Id).ToListAsync(_cancellationToken)).Should().BeEquivalentTo([failed.Id, waiting.Id]);
        (await store.AnyQueuedSinceAsync(EmailKind.Confirmation, _now.AddDays(-3), _cancellationToken)).Should().BeTrue();
        (await store.AnyQueuedSinceAsync(EmailKind.DailyLimitWarning, _now.AddDays(-3), _cancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task The_database_refuses_content_on_a_finished_email()
    {
        await using var data = await NewDatabaseAsync();
        var email = Email("ana@example.com", EmailKind.Confirmation, _now);
        await new OutboxStore(data.SystemFactory).AddAsync(email, _cancellationToken);

        await using var system = await data.SystemAsync(_cancellationToken);
        var act = () => system.Database.ExecuteSqlAsync($"UPDATE email_outbox SET status = 'Sent' WHERE id = {email.Id}", _cancellationToken);

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be("ck_email_outbox_content");
    }

    [Fact]
    public async Task The_app_role_cannot_read_or_write_the_outbox()
    {
        await using var data = await NewDatabaseAsync();
        await new OutboxStore(data.SystemFactory).AddAsync(Email("ana@example.com", EmailKind.AppointmentCode, _now), _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);

        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        var read = () => context.OutboxEmails.CountAsync(_cancellationToken);

        (await read.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    private async Task<DataAccess> NewDatabaseAsync() => new(await TestDatabase.CreateAsync(postgres.ConnectionString, _cancellationToken));

    private static OutboxEmail Email(string to, EmailKind kind, DateTimeOffset queuedAt) =>
        OutboxEmail.Queue(null, kind, new OutboxContent(to, $"About {to}", "Text", "<p>Html</p>", null, "Bella Salon"), queuedAt);
}
