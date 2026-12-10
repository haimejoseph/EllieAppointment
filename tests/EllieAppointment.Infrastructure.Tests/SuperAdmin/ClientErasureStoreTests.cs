using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;
using EllieAppointment.Infrastructure.SuperAdmin;
using EllieAppointment.Infrastructure.Tests.Appointments;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using EllieAppointment.Infrastructure.Tests.Posts;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.SuperAdmin;

/// <summary>Erasing a cancelled client's data on the real database.</summary>
public sealed class ClientErasureStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_table_with_a_client_column_is_either_erased_or_kept()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await using var system = await data.SystemAsync(_cancellationToken);

        var tables = await system.Database
            .SqlQuery<string>($"SELECT table_name::text AS \"Value\" FROM information_schema.columns WHERE column_name = 'client_id' AND table_schema = 'public' AND table_name <> 'clients'")
            .ToListAsync(_cancellationToken);

        tables.Should().BeEquivalentTo(ClientErasureStore.ErasedTables.Select(entry => entry.Table).Concat(ClientErasureStore.KeptTables),
            "a new client table must be added to the erasure (or, with a reason, to the kept tables)");
    }

    [Fact]
    public async Task Erasing_deletes_everything_but_the_client_its_payments_and_the_audit_log()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var (client, saved) = await FullClientAsync(data);
        var other = await data.CreateClientAsync(_cancellationToken);
        var otherSaved = await CatalogIsolationTests.AddCatalogAsync(data, other.Id);
        await AppointmentTestData.AddConfirmedAsync(data, other.Id, otherSaved);
        var now = DateTimeOffset.UtcNow;

        var outcome = (await data.Get<IClientErasureStore>().EraseAsync(client, loaded => loaded.MarkDataErased(now), _cancellationToken))!;

        outcome.Succeeded.Should().BeTrue(outcome.Error);
        outcome.Value.Should().Be(new ErasedClientData(Appointments: 1, Customers: 1, Staff: 1, Accounts: 1, Posts: 1));
        foreach (var (table, _) in ClientErasureStore.ErasedTables.Where(entry => entry.Table != "email_outbox"))
        {
            (await CountAsync(data, table, client)).Should().Be(0, $"{table} is erased");
        }

        (await CountAsync(data, "payments", client)).Should().Be(1);
        (await CountAsync(data, "appointments", other.Id)).Should().Be(1, "another client's data stays");
        (await CountAsync(data, "branches", other.Id)).Should().Be(1);
        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Clients.SingleAsync(row => row.Id == client, _cancellationToken)).DataErasedUtc.Should().BeCloseTo(now, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task A_refused_erasure_deletes_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var (client, _) = await FullClientAsync(data);

        var outcome = (await data.Get<IClientErasureStore>().EraseAsync(client, _ => Result.Failure("Not yet."), _cancellationToken))!;

        outcome.Error.Should().Be("Not yet.");
        (await CountAsync(data, "appointments", client)).Should().Be(1);
        (await CountAsync(data, "users", client)).Should().Be(1);
    }

    [Fact]
    public async Task Clients_cancelled_longer_than_the_kept_period_are_listed_as_due()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var due = await CancelledClientAsync(data, now.AddDays(-91));
        var notYet = await CancelledClientAsync(data, now.AddDays(-89));

        var listed = await data.Get<IClientErasureStore>().ListDueAsync(now, _cancellationToken);

        listed.Select(client => client.Id).Should().Contain(due).And.NotContain(notYet);
        (await data.Get<IClientErasureStore>().EraseAsync(due, client => client.MarkDataErased(now), _cancellationToken))!.Succeeded.Should().BeTrue();
        (await data.Get<IClientErasureStore>().ListDueAsync(now, _cancellationToken)).Select(client => client.Id).Should().NotContain(due);
        (await data.Get<IClientErasureStore>().EraseAsync(Guid.CreateVersion7(), client => client.MarkDataErased(now), _cancellationToken)).Should().BeNull();
    }

    /// <summary>A client with data in most tables: catalog, an appointment with its customer, an inquiry, a post, a theme, an owner, and a payment.</summary>
    private async Task<(Guid Client, CatalogIsolationTests.SavedCatalog Saved)> FullClientAsync(DataAccess data)
    {
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        await data.ForClient<Application.Appointments.IAppointmentStore>(client.Id).AddInquiryAsync(
            Inquiry.ForMessage(saved.BranchId, "Pedro", "pedro@example.com", null, "Hello", DateTimeOffset.UtcNow), _cancellationToken);
        await PostIsolationTests.AddPostAsync(data, client.Id, "News", published: true);
        await data.CreateUserAsync(AccountKind.Owner, client.Id, _cancellationToken);
        var superAdmin = await data.CreateUserAsync(AccountKind.SuperAdmin, null, _cancellationToken);
        await data.Get<IPaymentStore>().UpdateLedgerAsync(client.Id, (_, ledger) =>
        {
            ledger.Record(new PaymentDetails(1500m, "PHP", 1, PaymentMethod.BankTransfer, null, new DateOnly(2026, 12, 1), null), superAdmin.Id, DataAccess.Now);
            return Result.Success;
        }, _cancellationToken);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            system.Add(ClientTheme.Default(client.Id));
            await system.SaveChangesAsync(_cancellationToken);
        }

        await CancelAsync(data, client.Id, DateTimeOffset.UtcNow.AddDays(-100));
        return (client.Id, saved);
    }

    private async Task<Guid> CancelledClientAsync(DataAccess data, DateTimeOffset cancelled)
    {
        var client = await data.CreateClientAsync(_cancellationToken);
        await CancelAsync(data, client.Id, cancelled);
        return client.Id;
    }

    private async Task CancelAsync(DataAccess data, Guid clientId, DateTimeOffset cancelled)
    {
        await using var system = await data.SystemAsync(_cancellationToken);
        var client = await system.Clients.SingleAsync(row => row.Id == clientId, _cancellationToken);
        client.ChangeStatus(ClientStatus.Cancelled, cancelled);
        await system.SaveChangesAsync(_cancellationToken);
    }

    private async Task<int> CountAsync(DataAccess data, string table, Guid clientId)
    {
        await using var system = await data.SystemAsync(_cancellationToken);
#pragma warning disable EF1002 // The table names come from the store's fixed list.
        return await system.Database.SqlQueryRaw<int>($"SELECT count(*)::int AS \"Value\" FROM {table} WHERE client_id = {{0}}", clientId).SingleAsync(_cancellationToken);
#pragma warning restore EF1002
    }
}
