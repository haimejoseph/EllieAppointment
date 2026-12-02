using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Audit;

public sealed class AuditLogTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_entry_records_the_signed_in_admin_and_reads_back_with_the_client_name()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var adminId = Guid.NewGuid();
        data.CurrentAdmin.Admin = new CurrentAdminInfo(adminId, "Joseph", AccountKind.SuperAdmin);
        var audit = data.Get<IAuditLog>();

        await audit.RecordAsync(client.Id, AuditActions.ClientUpdated, "Saved settings.", client.Id, _cancellationToken);

        var entry = (await audit.ListAsync(client.Id, 10, _cancellationToken)).Should().ContainSingle().Subject;
        (entry.ActorName, entry.ClientName, entry.Action, entry.Summary).Should().Be(("Joseph", client.Name, "client.updated", "Saved settings."));
    }

    [Fact]
    public async Task Without_a_signed_in_admin_the_actor_is_the_system_unless_given()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var audit = data.Get<IAuditLog>();

        await audit.RecordAsync(client.Id, AuditActions.ClientFlaggedOverdue, "Flagged.", null, _cancellationToken);
        await audit.RecordAsync(client.Id, AuditActions.SignedIn, "Signed in.", null, _cancellationToken, new CurrentAdminInfo(Guid.NewGuid(), "Ana", AccountKind.Owner));

        (await audit.ListAsync(client.Id, 10, _cancellationToken)).Select(entry => entry.ActorName).Should().BeEquivalentTo(["System", "Ana"]);
    }

    [Theory]
    [InlineData("UPDATE audit_log SET summary = 'rewritten'")]
    [InlineData("DELETE FROM audit_log")]
    [InlineData("TRUNCATE audit_log")]
    public async Task Not_even_the_system_role_can_rewrite_or_delete_entries(string sql)
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await data.Get<IAuditLog>().RecordAsync(null, AuditActions.ClientCreated, "Entry.", null, _cancellationToken);
        await using var system = await data.SystemAsync(_cancellationToken);

        var execute = () => system.Database.ExecuteSqlRawAsync(sql, _cancellationToken);

        (await execute.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task A_clients_own_context_cannot_read_the_audit_log()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);

        var read = () => context.Database.ExecuteSqlRawAsync("SELECT count(*) FROM audit_log", _cancellationToken);

        (await read.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task Long_summaries_are_shortened_rather_than_refused()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var audit = data.Get<IAuditLog>();

        await audit.RecordAsync(client.Id, AuditActions.PaymentVoided, new string('x', 2000), null, _cancellationToken);

        (await audit.ListAsync(client.Id, 1, _cancellationToken)).Single().Summary.Should().HaveLength(500).And.EndWith("…");
    }
}
