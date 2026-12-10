using EllieAppointment.Application.Audit;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class ClientErasureHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);
    private readonly FakeClientStore _clients = new();
    private readonly FakeErasureStore _store;
    private readonly FakeFileStorage _files = new();
    private readonly FakeAuditLog _audit = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    public ClientErasureHandlerTests() => _store = new FakeErasureStore(_clients);

    private ClientErasureHandler Handler => new(_clients, _store, _files, _audit, new FixedTimeProvider(_now));

    [Fact]
    public async Task A_client_cancelled_over_90_days_ago_is_erased_and_its_receipts_kept()
    {
        var client = CancelledClient(_now.AddDays(-Client.DataKeptAfterCancelledDays));
        _files.Stored[$"{client.Id}/staff/a.jpg"] = [1];
        _files.Stored[$"{client.Id}/receipts/r.pdf"] = [2];
        var other = $"{Guid.NewGuid()}/staff/b.jpg";
        _files.Stored[other] = [3];

        var result = await Handler.EraseAsync(client.Id, "  client BELLA ", _cancellationToken);

        result.Succeeded.Should().BeTrue(result.Error);
        client.DataErasedUtc.Should().Be(_now);
        _store.Erased.Should().Equal(client.Id);
        _files.Stored.Keys.Should().BeEquivalentTo([$"{client.Id}/receipts/r.pdf", other]);
        var entry = _audit.Entries.Single();
        (entry.ClientId, entry.Action, entry.TargetId).Should().Be((client.Id, AuditActions.ClientDataErased, client.Id));
        entry.Summary.Should().Contain("4 appointments");
    }

    [Fact]
    public async Task The_typed_name_must_match()
    {
        var client = CancelledClient(_now.AddDays(-120));

        var result = await Handler.EraseAsync(client.Id, "Client bell", _cancellationToken);

        result.Error.Should().Contain("Type the client's name");
        client.DataErasedUtc.Should().BeNull();
        _store.Erased.Should().BeEmpty();
        _audit.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_client_inside_the_kept_period_is_refused_and_keeps_its_files()
    {
        var client = CancelledClient(_now.AddDays(-30));
        _files.Stored[$"{client.Id}/staff/a.jpg"] = [1];

        var result = await Handler.EraseAsync(client.Id, client.Name, _cancellationToken);

        result.Error.Should().Contain("kept for 90 days").And.Contain("2027-02-08");
        _files.Stored.Should().ContainKey($"{client.Id}/staff/a.jpg");
        _audit.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task An_active_client_is_refused()
    {
        var client = _clients.AddClient("bella");

        var result = await Handler.EraseAsync(client.Id, client.Name, _cancellationToken);

        result.Error.Should().Contain("Only a cancelled client");
    }

    [Fact]
    public async Task A_missing_client_is_refused()
    {
        var result = await Handler.EraseAsync(Guid.NewGuid(), "Anyone", _cancellationToken);

        result.Error.Should().Contain("not found");
    }

    private Client CancelledClient(DateTimeOffset cancelled)
    {
        var client = _clients.AddClient("bella");
        client.ChangeStatus(ClientStatus.Cancelled, cancelled).Succeeded.Should().BeTrue();
        return client;
    }

    private sealed class FakeErasureStore(FakeClientStore clients) : IClientErasureStore
    {
        public List<Guid> Erased { get; } = [];

        public Task<IReadOnlyList<ClientDueForErasure>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClientDueForErasure>>(clients.Clients
                .Where(client => client.IsDueForErasure(now))
                .Select(client => new ClientDueForErasure(client.Id, client.Name, client.CancelledUtc!.Value))
                .ToList());

        public Task<Result<ErasedClientData>?> EraseAsync(Guid clientId, Func<Client, Result> mark, CancellationToken cancellationToken)
        {
            if (clients.Clients.SingleOrDefault(client => client.Id == clientId) is not { } client)
            {
                return Task.FromResult<Result<ErasedClientData>?>(null);
            }

            var marked = mark(client);
            if (!marked.Succeeded)
            {
                return Task.FromResult<Result<ErasedClientData>?>(Result.Failure<ErasedClientData>(marked.Error!));
            }

            Erased.Add(clientId);
            return Task.FromResult<Result<ErasedClientData>?>(Result.Of(new ErasedClientData(4, 3, 2, 1, 0)));
        }
    }
}
