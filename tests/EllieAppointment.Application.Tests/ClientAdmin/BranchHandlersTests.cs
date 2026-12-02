using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Tests.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Application.Tests.ClientAdmin;

/// <summary>
/// Owner-only branch and manager work, and the branch limits of a branch manager. The checks run in the
/// Application layer, so they hold whichever screen or endpoint calls them.
/// </summary>
public sealed class BranchHandlersTests
{
    private static readonly Guid _clientId = Guid.CreateVersion7();
    private static readonly Guid _ownerId = Guid.NewGuid();

    private readonly FakeBranchStore _store = new(_clientId, branchLimit: 3);
    private readonly FakeAccounts _accounts = new();
    private readonly FakeAuditLog _audit = new();
    private readonly SettableCurrentAdmin _currentAdmin = new() { Admin = new CurrentAdminInfo(_ownerId, "Olivia Owner", AccountKind.Owner) };
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_adds_a_branch_with_a_slug_made_from_its_name()
    {
        var result = await Branches().AddAsync(new BranchInput("Quezon City", null, "25 Tomas Morato", "Quezon City", "Metro Manila", null, "+63 2 8765", "qc@bella.example"), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var branch = _store.Branches.Single(saved => saved.Id == result.Value);
        (branch.Slug, branch.City, branch.Email).Should().Be(("quezon-city", "Quezon City", "qc@bella.example"));
        _audit.Entries.Should().Equal((_clientId, "branch.added", "Added the branch Quezon City.", result.Value));
    }

    [Theory]
    [InlineData(AccountKind.BranchManager)]
    [InlineData(AccountKind.SuperAdmin)]
    public async Task Only_the_owner_manages_branches(AccountKind kind)
    {
        _currentAdmin.Admin = new CurrentAdminInfo(Guid.NewGuid(), "Someone", kind);
        var main = _store.Add("Main");

        (await Branches().AddAsync(new BranchInput("Cebu", null, null, null, null, null, null, null), _cancellationToken)).Error.Should().Contain("Only the business owner");
        (await Branches().UpdateAsync(main.Id, new BranchInput("Renamed", null, null, null, null, null, null, null), _cancellationToken)).Succeeded.Should().BeFalse();
        (await Branches().DeactivateAsync(main.Id, _cancellationToken)).Succeeded.Should().BeFalse();

        main.Name.Should().Be("Main");
        _audit.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Branch_details_are_validated()
    {
        (await Branches().AddAsync(new BranchInput(" ", null, null, null, null, null, null, null), _cancellationToken)).Error.Should().Contain("branch name");
        (await Branches().AddAsync(new BranchInput("Cebu", null, null, null, null, null, null, "not an email"), _cancellationToken)).Error.Should().Contain("email");
        (await Branches().AddAsync(new BranchInput("Cebu", null, new string('x', 301), null, null, null, null, null), _cancellationToken)).Error.Should().Contain("address");
    }

    [Fact]
    public async Task The_owner_invites_a_manager_for_chosen_branches()
    {
        var cebu = _store.Add("Cebu");

        var result = await Managers().InviteAsync(" Mark Manager ", "mark@example.com", [cebu.Id], _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _accounts.Invited.Single().Invitation.Should().Be(new AccountInvitation(_clientId, AccountKind.BranchManager, "mark@example.com", "Mark Manager", "Bella Salon"));
        _store.Assignments.Should().Equal(new ManagerAssignment(result.Value, cebu.Id));
        _audit.Entries.Single().Summary.Should().Be("Invited Mark Manager (mark@example.com) as branch manager.");
    }

    [Fact]
    public async Task A_manager_needs_at_least_one_existing_branch()
    {
        (await Managers().InviteAsync("Mark", "mark@example.com", [], _cancellationToken)).Error.Should().Contain("at least one branch");
        (await Managers().InviteAsync("Mark", "mark@example.com", [Guid.NewGuid()], _cancellationToken)).Error.Should().Contain("no longer exists");
        _accounts.Invited.Should().BeEmpty();
    }

    [Fact]
    public async Task A_manager_of_another_business_cannot_be_changed_removed_or_reinvited()
    {
        var cebu = _store.Add("Cebu");
        var foreignManager = Guid.NewGuid();
        _accounts.Existing.Add(new AdminAccountInfo(foreignManager, Guid.CreateVersion7(), "Foreign", "f@example.com", AccountKind.BranchManager, false, false, false));

        (await Managers().ChangeBranchesAsync(foreignManager, [cebu.Id], _cancellationToken)).Succeeded.Should().BeFalse();
        (await Managers().RemoveAsync(foreignManager, _cancellationToken)).Succeeded.Should().BeFalse();
        (await Managers().ResendInviteAsync(foreignManager, _cancellationToken)).Succeeded.Should().BeFalse();

        _accounts.Removed.Should().BeEmpty();
        _store.Assignments.Should().BeEmpty();
    }

    [Fact]
    public async Task The_owner_account_cannot_be_removed_as_a_manager()
    {
        _accounts.Existing.Add(new AdminAccountInfo(_ownerId, _clientId, "Olivia Owner", "o@example.com", AccountKind.Owner, true, true, false));

        (await Managers().RemoveAsync(_ownerId, _cancellationToken)).Succeeded.Should().BeFalse();

        _accounts.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task A_managers_branches_are_replaced_and_the_manager_can_be_removed()
    {
        var cebu = _store.Add("Cebu");
        var davao = _store.Add("Davao");
        var managerId = Guid.NewGuid();
        _accounts.Existing.Add(new AdminAccountInfo(managerId, _clientId, "Mark", "mark@example.com", AccountKind.BranchManager, true, true, false));
        _store.Assignments.Add(new ManagerAssignment(managerId, cebu.Id));

        (await Managers().ChangeBranchesAsync(managerId, [davao.Id], _cancellationToken)).Succeeded.Should().BeTrue();
        _store.Assignments.Should().Equal(new ManagerAssignment(managerId, davao.Id));

        (await Managers().RemoveAsync(managerId, _cancellationToken)).Succeeded.Should().BeTrue();
        _accounts.Removed.Should().Equal(managerId);
    }

    [Fact]
    public async Task A_branch_manager_sees_only_their_branches_and_the_owner_sees_all()
    {
        var cebu = _store.Add("Cebu");
        _store.Add("Davao");
        var managerId = Guid.NewGuid();
        _store.Assignments.Add(new ManagerAssignment(managerId, cebu.Id));
        var access = new BranchAccess(_currentAdmin, _store);

        (await access.VisibleBranchesAsync(_cancellationToken)).Should().HaveCount(2);

        _currentAdmin.Admin = new CurrentAdminInfo(managerId, "Mark", AccountKind.BranchManager);
        (await access.VisibleBranchesAsync(_cancellationToken)).Select(branch => branch.Name).Should().Equal("Cebu");
        (await access.CanUseBranchAsync(cebu.Id, _cancellationToken)).Should().BeTrue();

        _currentAdmin.Admin = new CurrentAdminInfo(Guid.NewGuid(), "Other manager", AccountKind.BranchManager);
        (await access.VisibleBranchesAsync(_cancellationToken)).Should().BeEmpty();

        _currentAdmin.Admin = null;
        (await access.VisibleBranchesAsync(_cancellationToken)).Should().BeEmpty();
    }

    private BranchesHandler Branches() => new(_store, new BranchAccess(_currentAdmin, _store), new FixedClient(_clientId), _audit, TimeProvider.System);

    private BranchManagersHandler Managers() => new(_store, _accounts, new BranchAccess(_currentAdmin, _store), new FixedClient(_clientId), _audit);

    private sealed class FixedClient(Guid clientId) : IClientContext
    {
        public Guid? ClientId => clientId;
    }

    private sealed class SettableCurrentAdmin : ICurrentAdmin
    {
        public CurrentAdminInfo? Admin { get; set; }

        public Task<CurrentAdminInfo?> GetAsync() => Task.FromResult(Admin);
    }

    private sealed class FakeBranchStore(Guid clientId, int branchLimit) : IBranchStore
    {
        public List<Branch> Branches { get; } = [];

        public List<ManagerAssignment> Assignments { get; } = [];

        public Branch Add(string name)
        {
            var branch = new Branch(name, Slugs.FromName(name), DateTimeOffset.UtcNow);
            branch.AssignToClient(clientId);
            Branches.Add(branch);
            return branch;
        }

        public Task<IReadOnlyList<BranchDetails>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BranchDetails>>(Branches
                .Select(branch => new BranchDetails(branch.Id, branch.Name, branch.Slug, branch.AddressLine, branch.City, branch.Province, branch.PostalCode, branch.Phone, branch.Email, branch.IsActive))
                .ToList());

        public Task<string> ClientNameAsync(CancellationToken cancellationToken) => Task.FromResult("Bella Salon");

        public Task<Result> UpdateAsync(Func<ClientBranches, Result> change, CancellationToken cancellationToken)
        {
            var set = new ClientBranches(clientId, branchLimit, Branches);
            var result = change(set);
            if (result.Succeeded)
            {
                Branches.AddRange(set.Added);
            }

            return Task.FromResult(result);
        }

        public Task<IReadOnlyList<ManagerAssignment>> ListAssignmentsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ManagerAssignment>>(Assignments.ToList());

        public Task SetManagerBranchesAsync(Guid userId, IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken)
        {
            Assignments.RemoveAll(assignment => assignment.UserId == userId);
            Assignments.AddRange(branchIds.Select(branchId => new ManagerAssignment(userId, branchId)));
            return Task.CompletedTask;
        }
    }
}
