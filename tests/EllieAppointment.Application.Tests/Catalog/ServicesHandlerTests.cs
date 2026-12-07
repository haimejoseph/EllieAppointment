using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Tests.SuperAdmin;

namespace EllieAppointment.Application.Tests.Catalog;

/// <summary>Services are owner-only, and the overview tells the owner where each one can actually be booked.</summary>
public sealed class ServicesHandlerTests
{
    private static readonly Guid _clientId = Guid.CreateVersion7();

    private readonly FakeCatalogStore _store = new(_clientId);
    private readonly FakeAuditLog _audit = new();
    private readonly SettableCurrentAdmin _currentAdmin = new() { Admin = new CurrentAdminInfo(Guid.NewGuid(), "Olivia Owner", AccountKind.Owner) };
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_adds_a_service_offered_at_the_chosen_branches()
    {
        var makati = _store.AddBranch("Makati");
        _store.AddBranch("Cebu");

        var result = await Handler().AddAsync(Input("Haircut", [makati.Id]) with { Price = 350m, BufferAfterMinutes = 10, Description = "Wash and cut." }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var service = _store.Services.Single();
        (service.Id, service.Name, service.DurationMinutes, service.Price, service.BufferAfterMinutes, service.Description)
            .Should().Be((result.Value, "Haircut", 45, 350m, 10, "Wash and cut."));
        _store.BranchServices.Select(link => link.BranchId).Should().Equal(makati.Id);
        _audit.Entries.Should().Equal((_clientId, "service.added", "Added the service Haircut.", result.Value));
    }

    [Theory]
    [InlineData(AccountKind.BranchManager)]
    [InlineData(AccountKind.SuperAdmin)]
    public async Task Only_the_owner_manages_services(AccountKind kind)
    {
        var makati = _store.AddBranch("Makati");
        var existing = await Handler().AddAsync(Input("Haircut", [makati.Id]), _cancellationToken);
        _audit.Entries.Clear();
        _currentAdmin.Admin = new CurrentAdminInfo(Guid.NewGuid(), "Someone", kind);

        (await Handler().AddAsync(Input("Color", [makati.Id]), _cancellationToken)).Error.Should().Contain("Only the business owner");
        (await Handler().UpdateAsync(existing.Value, Input("Renamed", []), _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().DeactivateAsync(existing.Value, _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().ListAsync(_cancellationToken)).Services.Should().BeEmpty();

        _store.Services.Single().Name.Should().Be("Haircut");
        _store.Services.Single().IsActive.Should().BeTrue();
        _audit.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Service_details_are_validated()
    {
        (await Handler().AddAsync(Input(" ", []), _cancellationToken)).Error.Should().Contain("service name");
        (await Handler().AddAsync(Input("Haircut", []) with { DurationMinutes = 0 }, _cancellationToken)).Error.Should().Contain("duration");
        (await Handler().AddAsync(Input("Haircut", []) with { Price = -1m }, _cancellationToken)).Error.Should().Contain("price");
        (await Handler().AddAsync(Input("Haircut", []) with { BufferBeforeMinutes = -5 }, _cancellationToken)).Error.Should().Contain("Buffers");
        (await Handler().AddAsync(Input("Haircut", []) with { Description = new string('x', 2001) }, _cancellationToken)).Error.Should().Contain("description");
        _store.Services.Should().BeEmpty();
    }

    [Fact]
    public async Task A_service_cannot_be_offered_at_a_branch_that_does_not_exist()
    {
        var result = await Handler().AddAsync(Input("Haircut", [Guid.NewGuid()]), _cancellationToken);

        result.Error.Should().Contain("branch no longer exists");
        _store.Services.Should().BeEmpty();
    }

    [Fact]
    public async Task Editing_replaces_the_details_and_the_branches()
    {
        var makati = _store.AddBranch("Makati");
        var cebu = _store.AddBranch("Cebu");
        var added = await Handler().AddAsync(Input("Haircut", [makati.Id]), _cancellationToken);

        var result = await Handler().UpdateAsync(added.Value, Input("Haircut and style", [cebu.Id]) with { DurationMinutes = 60, Price = null }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        (_store.Services.Single().Name, _store.Services.Single().DurationMinutes).Should().Be(("Haircut and style", 60));
        _store.BranchServices.Select(link => link.BranchId).Should().Equal(cebu.Id);
        _audit.Entries.Last().Action.Should().Be("service.updated");
    }

    [Fact]
    public async Task The_overview_shows_where_a_service_can_be_booked()
    {
        var makati = _store.AddBranch("Makati");
        var cebu = _store.AddBranch("Cebu");
        _store.AddBranch("Davao");
        var haircut = await Handler().AddAsync(Input("Haircut", [makati.Id, cebu.Id]), _cancellationToken);
        await new StaffHandlerFactory(_store, _currentAdmin, _clientId).Create()
            .AddAsync(new StaffInput(makati.Id, "Ana", null, [haircut.Value]), _cancellationToken);

        var list = await Handler().ListAsync(_cancellationToken);

        list.Currency.Should().Be("PHP");
        list.Branches.Select(branch => branch.Name).Should().Equal("Cebu", "Davao", "Makati");
        list.Services.Single().Branches.Should().Equal(
            new ServiceAtBranch(cebu.Id, "Cebu", IsOffered: true, QualifiedStaff: 0, IsBookable: false),
            new ServiceAtBranch(_store.Branches[2].Id, "Davao", IsOffered: false, QualifiedStaff: 0, IsBookable: false),
            new ServiceAtBranch(makati.Id, "Makati", IsOffered: true, QualifiedStaff: 1, IsBookable: true));
    }

    [Fact]
    public async Task A_service_is_deactivated_and_reactivated_with_an_audit_entry()
    {
        var added = await Handler().AddAsync(Input("Haircut", []), _cancellationToken);

        (await Handler().DeactivateAsync(added.Value, _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().DeactivateAsync(added.Value, _cancellationToken)).Error.Should().Contain("already inactive");
        (await Handler().ReactivateAsync(added.Value, _cancellationToken)).Succeeded.Should().BeTrue();

        _audit.Entries.Select(entry => entry.Summary).Should().Equal(
            "Added the service Haircut.", "Deactivated the service Haircut.", "Reactivated the service Haircut.");
    }

    private static ServiceInput Input(string name, IReadOnlyCollection<Guid> branchIds) => new(name, null, 45, null, 0, 0, branchIds);

    private ServicesHandler Handler() =>
        new(_store, new BranchAccess(_currentAdmin, _store), new FixedClient(_clientId), _audit, TimeProvider.System);
}

/// <summary>A <see cref="StaffHandler"/> over a fake store, for tests that need staff as setup.</summary>
internal sealed class StaffHandlerFactory(FakeCatalogStore store, ICurrentAdmin currentAdmin, Guid clientId)
{
    public FakeFileStorage Files { get; } = new();

    public FakeImageProcessor Images { get; } = new();

    public FakeAuditLog Audit { get; } = new();

    public StaffHandler Create() =>
        new(store, new BranchAccess(currentAdmin, store), new FixedClient(clientId), Audit, Files, Images, TimeProvider.System);
}
