using EllieAppointment.Application.Email;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class OverdueClientsHandlerTests
{
    private readonly FakeClientStore _store = new();
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingSender _emails = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 3, 1, 1, 0, 0, TimeSpan.Zero));
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Overdue_clients_are_flagged_and_every_super_admin_is_told_once()
    {
        var overdue = _store.AddClient("late", createdUtc: new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));
        _store.AddClient("recent", createdUtc: new DateTimeOffset(2026, 2, 25, 3, 0, 0, TimeSpan.Zero));
        _accounts.SuperAdminEmails.AddRange(["me@example.com", "partner@example.com"]);

        var flagged = await Handler().FlagAsync(_cancellationToken);

        flagged.Should().Equal(new OverdueClient(overdue.Id, overdue.Name, new DateOnly(2026, 1, 24)));
        _emails.Sent.Select(message => message.To).Should().Equal("me@example.com", "partner@example.com");
        _emails.Sent[0].Subject.Should().Be("1 client is overdue");
        _emails.Sent[0].TextBody.Should().Contain("Client late: paid until 2026-01-24").And.Contain("Nothing was changed");
        overdue.Status.Should().Be(ClientStatus.Active);
        _audit.Entries.Should().Equal((overdue.Id, "client.flagged_overdue", "Flagged as overdue (paid until 2026-01-24).", overdue.Id));

        (await Handler().FlagAsync(_cancellationToken)).Should().BeEmpty();
        _emails.Sent.Should().HaveCount(2, "a client is reported once");
    }

    [Fact]
    public async Task Nothing_is_sent_when_no_client_is_overdue()
    {
        _store.AddClient("recent", createdUtc: new DateTimeOffset(2026, 2, 25, 3, 0, 0, TimeSpan.Zero));
        _accounts.SuperAdminEmails.Add("me@example.com");

        (await Handler().FlagAsync(_cancellationToken)).Should().BeEmpty();

        _emails.Sent.Should().BeEmpty();
    }

    private OverdueClientsHandler Handler() => new(_store, _accounts, _emails, _audit, _time);

    private sealed class RecordingSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.FromResult(EmailSendResult.Sent(null));
        }
    }
}
