using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

/// <summary>
/// Admin user accounts: a client's context sees only that client's users and never the super-admin, cannot change
/// any user, and cannot reach authenticator keys or recovery codes at all. Identity works through system access.
/// </summary>
public sealed class UserIsolationTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_users_and_never_the_super_admin()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var ownerA = await data.CreateUserAsync(AccountKind.Owner, clientA.Id, _cancellationToken);
        await data.CreateUserAsync(AccountKind.Owner, clientB.Id, _cancellationToken);
        await data.CreateUserAsync(AccountKind.SuperAdmin, null, _cancellationToken);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Users.Select(user => user.Id).ToListAsync(_cancellationToken)).Should().Equal(ownerA.Id);
        (await context.Users.IgnoreQueryFilters().Select(user => user.Id).ToListAsync(_cancellationToken)).Should().Equal(ownerA.Id);
        (await DataAccess.QueryAsync<Guid>(context, "SELECT id FROM users", _cancellationToken)).Should().Equal(ownerA.Id);
    }

    [Fact]
    public async Task Without_a_client_no_users_are_visible()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await data.CreateUserAsync(AccountKind.SuperAdmin, null, _cancellationToken);
        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await DataAccess.QueryAsync<long>(context, "SELECT count(*) FROM users", _cancellationToken)).Should().Equal(0);
    }

    [Theory]
    [InlineData("UPDATE users SET full_name = 'Hacked'")]
    [InlineData("UPDATE users SET password_hash = 'x'")]
    [InlineData("DELETE FROM users")]
    [InlineData("SELECT count(*) FROM user_tokens")]
    [InlineData("SELECT count(*) FROM user_claims")]
    [InlineData("SELECT count(*) FROM user_logins")]
    public async Task The_app_role_cannot_change_users_or_read_their_secrets(string sql)
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await data.CreateUserAsync(AccountKind.Owner, client.Id, _cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);

        var execute = () => context.Database.ExecuteSqlRawAsync(sql, _cancellationToken);

        (await execute.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task A_client_context_refuses_to_create_a_user()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        context.Users.Add(new AppUser("ana@example.com", "Ana", AccountKind.BranchManager, client.Id, DataAccess.Now));

        var save = () => context.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*through Identity*");
    }

    [Fact]
    public async Task A_user_cannot_move_to_another_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var user = await data.CreateUserAsync(AccountKind.Owner, clientA.Id, _cancellationToken);

        await using var system = await data.SystemAsync(_cancellationToken);
        var loaded = await system.Users.SingleAsync(candidate => candidate.Id == user.Id, _cancellationToken);
        system.Entry(loaded).Property(candidate => candidate.ClientId).CurrentValue = clientB.Id;

        var save = () => system.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*cannot move*");
    }

    [Fact]
    public async Task An_email_belongs_to_one_business_even_across_clients()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var email = $"same{Guid.NewGuid():N}@example.com";

        await using var system = await data.SystemAsync(_cancellationToken);
        system.Users.Add(NewUser(email, clientA.Id));
        await system.SaveChangesAsync(_cancellationToken);
        system.Users.Add(NewUser(email, clientB.Id));

        var save = () => system.SaveChangesAsync(_cancellationToken);

        (await save.Should().ThrowAsync<DbUpdateException>()).WithInnerException<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
    }

    private static AppUser NewUser(string email, Guid clientId) =>
        new(email, "Same Person", AccountKind.Owner, clientId, DataAccess.Now)
        {
            NormalizedEmail = email.ToUpperInvariant(),
            NormalizedUserName = email.ToUpperInvariant(),
        };
}
