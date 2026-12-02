using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.ClientAdmin;

/// <summary>The owner's branch work runs inside one client's data: other clients' branches and assignments are out of reach.</summary>
public sealed class BranchStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_lists_and_changes_only_its_own_branches()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var storeA = data.ForClient<IBranchStore>(clientA.Id);

        var branches = await storeA.ListAsync(_cancellationToken);
        var result = await storeA.UpdateAsync(set => set.Deactivate(Guid.NewGuid()), _cancellationToken);

        branches.Should().ContainSingle().Which.Name.Should().Be("Main");
        result.Succeeded.Should().BeFalse();
        (await data.ForClient<IBranchStore>(clientB.Id).ListAsync(_cancellationToken)).Should().ContainSingle()
            .Which.Id.Should().NotBe(branches[0].Id);
        (await storeA.ClientNameAsync(_cancellationToken)).Should().Be(clientA.Name);
    }

    [Fact]
    public async Task The_branch_limit_comes_from_the_clients_own_record()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<IBranchStore>(client.Id);

        var refused = await store.UpdateAsync(set => set.Add("Cebu", "cebu", DataAccess.Now), _cancellationToken);

        refused.Error.Should().Contain("allows 1 active branch");
        (await store.ListAsync(_cancellationToken)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_new_branch_is_saved_for_the_signed_in_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            (await system.Clients.SingleAsync(saved => saved.Id == client.Id, _cancellationToken)).SetBranchLimit(2);
            await system.SaveChangesAsync(_cancellationToken);
        }

        var store = data.ForClient<IBranchStore>(client.Id);
        (await store.UpdateAsync(set => set.Add("Cebu", "cebu", DataAccess.Now), _cancellationToken)).Succeeded.Should().BeTrue();

        await using var check = await data.SystemAsync(_cancellationToken);
        (await check.Branches.CountAsync(branch => branch.ClientId == client.Id, _cancellationToken)).Should().Be(2);
    }

    [Fact]
    public async Task Without_a_client_nothing_is_listed_or_changed()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<IBranchStore>(null);

        (await store.ListAsync(_cancellationToken)).Should().BeEmpty();
        (await store.UpdateAsync(_ => Result.Success, _cancellationToken)).Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Manager_assignments_are_replaced_and_kept_per_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var managerA = await data.CreateUserAsync(AccountKind.BranchManager, clientA.Id, _cancellationToken);
        var managerB = await data.CreateUserAsync(AccountKind.BranchManager, clientB.Id, _cancellationToken);
        var storeA = data.ForClient<IBranchStore>(clientA.Id);
        var storeB = data.ForClient<IBranchStore>(clientB.Id);
        var branchA = (await storeA.ListAsync(_cancellationToken)).Single().Id;
        var branchB = (await storeB.ListAsync(_cancellationToken)).Single().Id;

        await storeA.SetManagerBranchesAsync(managerA.Id, [branchA], _cancellationToken);
        await storeB.SetManagerBranchesAsync(managerB.Id, [branchB], _cancellationToken);
        await storeA.SetManagerBranchesAsync(managerA.Id, [branchA], _cancellationToken);

        (await storeA.ListAssignmentsAsync(_cancellationToken)).Should().Equal(new ManagerAssignment(managerA.Id, branchA));
        (await storeB.ListAssignmentsAsync(_cancellationToken)).Should().Equal(new ManagerAssignment(managerB.Id, branchB));
    }

    [Fact]
    public async Task Assignments_of_another_client_are_invisible_even_to_raw_sql()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var managerB = await data.CreateUserAsync(AccountKind.BranchManager, clientB.Id, _cancellationToken);
        var storeB = data.ForClient<IBranchStore>(clientB.Id);
        await storeB.SetManagerBranchesAsync(managerB.Id, [(await storeB.ListAsync(_cancellationToken)).Single().Id], _cancellationToken);

        await using var contextA = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await contextA.BranchManagerAssignments.IgnoreQueryFilters().CountAsync(_cancellationToken)).Should().Be(0);
        (await DataAccess.QueryAsync<long>(contextA, "SELECT count(*) FROM branch_managers", _cancellationToken)).Should().Equal(0);
    }

    [Fact]
    public async Task An_assignment_for_another_client_is_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var managerB = await data.CreateUserAsync(AccountKind.BranchManager, clientB.Id, _cancellationToken);
        var branchB = (await data.ForClient<IBranchStore>(clientB.Id).ListAsync(_cancellationToken)).Single().Id;
        await using var contextA = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var insert = () => contextA.Database.ExecuteSqlAsync(
            $"INSERT INTO branch_managers (id, client_id, user_id, branch_id, created_utc) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, {managerB.Id}, {branchB}, {DataAccess.Now})",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task Removing_a_manager_removes_their_branch_access()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var manager = await data.CreateUserAsync(AccountKind.BranchManager, client.Id, _cancellationToken);
        var store = data.ForClient<IBranchStore>(client.Id);
        await store.SetManagerBranchesAsync(manager.Id, [(await store.ListAsync(_cancellationToken)).Single().Id], _cancellationToken);

        (await data.Get<IAdminAccounts>().RemoveAsync(manager.Id, _cancellationToken)).Succeeded.Should().BeTrue();

        (await store.ListAssignmentsAsync(_cancellationToken)).Should().BeEmpty();
        await using var scope = data.Get<IServiceScopeFactory>().CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByIdAsync(manager.Id.ToString())).Should().BeNull();
    }
}
