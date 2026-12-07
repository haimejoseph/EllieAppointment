using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Tests.Files;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Tests.Catalog;

/// <summary>
/// Owners manage every branch's staff and branch managers only their own branches' staff. Row-level security
/// separates clients, not branches, so these checks are the only thing keeping a manager to their branches.
/// </summary>
public sealed class StaffHandlerTests
{
    private static readonly Guid _clientId = Guid.CreateVersion7();
    private static readonly Guid _managerId = Guid.NewGuid();

    private readonly FakeCatalogStore _store = new(_clientId);
    private readonly SettableCurrentAdmin _currentAdmin = new() { Admin = new CurrentAdminInfo(Guid.NewGuid(), "Olivia Owner", AccountKind.Owner) };
    private readonly StaffHandlerFactory _factory;
    private readonly Branch _makati;
    private readonly Branch _cebu;
    private readonly Service _haircut;
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    public StaffHandlerTests()
    {
        _factory = new StaffHandlerFactory(_store, _currentAdmin, _clientId);
        _makati = _store.AddBranch("Makati");
        _cebu = _store.AddBranch("Cebu");
        _haircut = new Service("Haircut", 45, DateTimeOffset.UtcNow);
        _haircut.AssignToClient(_clientId);
        _store.Services.Add(_haircut);
        _store.Assignments.Add(new ManagerAssignment(_managerId, _makati.Id));
    }

    [Fact]
    public async Task The_owner_adds_staff_with_their_services()
    {
        var result = await Handler().AddAsync(new StaffInput(_cebu.Id, " Ana Santos ", "Senior stylist.", [_haircut.Id]), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var member = _store.Staff.Single();
        (member.Id, member.BranchId, member.Name, member.Bio, member.ClientId).Should().Be((result.Value, _cebu.Id, "Ana Santos", "Senior stylist.", _clientId));
        _store.StaffServices.Select(link => link.ServiceId).Should().Equal(_haircut.Id);
        _factory.Audit.Entries.Should().Equal((_clientId, "staff.added", "Added the staff member Ana Santos.", result.Value));
    }

    [Fact]
    public async Task A_branch_manager_adds_staff_only_to_their_own_branches()
    {
        SignInAsManager();

        (await Handler().AddAsync(new StaffInput(_makati.Id, "Ana", null, []), _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().AddAsync(new StaffInput(_cebu.Id, "Ben", null, []), _cancellationToken)).Error.Should().Contain("cannot add staff to that branch");

        _store.Staff.Select(member => member.Name).Should().Equal("Ana");
    }

    [Fact]
    public async Task A_branch_manager_lists_only_their_branches_staff()
    {
        var ana = await AddStaffAsync(_makati, "Ana");
        await AddStaffAsync(_cebu, "Ben");
        SignInAsManager();

        var list = await Handler().ListAsync(_cancellationToken);

        list.Branches.Select(branch => branch.Name).Should().Equal("Makati");
        list.Staff.Should().ContainSingle().Which.Should().BeEquivalentTo(new StaffDetails(ana, _makati.Id, "Makati", "Ana", null, true, null, []));
        list.Services.Should().ContainSingle().Which.Name.Should().Be("Haircut");
    }

    [Fact]
    public async Task A_branch_manager_cannot_change_another_branchs_staff()
    {
        var ben = await AddStaffAsync(_cebu, "Ben");
        SignInAsManager();

        (await Handler().UpdateAsync(ben, new StaffInput(_cebu.Id, "Hacked", null, []), _cancellationToken)).Error.Should().Contain("not at one of your branches");
        (await Handler().UpdateAsync(ben, new StaffInput(_makati.Id, "Ben", null, []), _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().DeactivateAsync(ben, _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().SetPhotoAsync(ben, Photo(), _cancellationToken)).Succeeded.Should().BeFalse();

        var member = _store.Staff.Single();
        (member.Name, member.BranchId, member.IsActive, member.PhotoKey).Should().Be(("Ben", _cebu.Id, true, (string?)null));
        _factory.Files.Stored.Should().BeEmpty("a refused photo is not written");
    }

    [Fact]
    public async Task A_branch_manager_cannot_move_their_staff_to_a_branch_they_do_not_manage()
    {
        var ana = await AddStaffAsync(_makati, "Ana");
        SignInAsManager();

        var result = await Handler().UpdateAsync(ana, new StaffInput(_cebu.Id, "Ana", null, []), _cancellationToken);

        result.Error.Should().Contain("cannot move staff to that branch");
        _store.Staff.Single().BranchId.Should().Be(_makati.Id);
    }

    [Fact]
    public async Task The_owner_moves_staff_between_branches_and_changes_their_services()
    {
        var ana = await AddStaffAsync(_makati, "Ana", _haircut.Id);

        var result = await Handler().UpdateAsync(ana, new StaffInput(_cebu.Id, "Ana Santos", "Moved to Cebu.", []), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        (_store.Staff.Single().BranchId, _store.Staff.Single().Name).Should().Be((_cebu.Id, "Ana Santos"));
        _store.StaffServices.Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_details_and_services_are_validated()
    {
        (await Handler().AddAsync(new StaffInput(_makati.Id, "  ", null, []), _cancellationToken)).Error.Should().Contain("name");
        (await Handler().AddAsync(new StaffInput(_makati.Id, "Ana", new string('x', 1001), []), _cancellationToken)).Error.Should().Contain("bio");
        (await Handler().AddAsync(new StaffInput(_makati.Id, "Ana", null, [Guid.NewGuid()]), _cancellationToken)).Error.Should().Contain("service no longer exists");
        _store.Staff.Should().BeEmpty();
    }

    [Fact]
    public async Task The_staff_limit_is_enforced_for_new_and_reactivated_staff()
    {
        _store.StaffLimit = 1;
        var ana = await AddStaffAsync(_makati, "Ana");

        (await Handler().AddAsync(new StaffInput(_cebu.Id, "Ben", null, []), _cancellationToken)).Error.Should().Contain("allows 1 active staff");

        (await Handler().DeactivateAsync(ana, _cancellationToken)).Succeeded.Should().BeTrue();
        var ben = (await Handler().AddAsync(new StaffInput(_cebu.Id, "Ben", null, []), _cancellationToken)).Value;
        (await Handler().ReactivateAsync(ana, _cancellationToken)).Error.Should().Contain("allows 1 active staff");
        (await Handler().ListAsync(_cancellationToken)).Should().Match<StaffList>(list => list.StaffLimit == 1 && list.ActiveStaff == 1);
        ben.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_photo_is_stored_resized_in_the_clients_folder_and_replaces_the_old_one()
    {
        var ana = await AddStaffAsync(_makati, "Ana");

        (await Handler().SetPhotoAsync(ana, Photo(), _cancellationToken)).Succeeded.Should().BeTrue();
        var firstKey = _store.Staff.Single().PhotoKey!;
        (await Handler().SetPhotoAsync(ana, Photo(), _cancellationToken)).Succeeded.Should().BeTrue();

        var member = _store.Staff.Single();
        member.PhotoKey.Should().StartWith($"{_clientId}/staff/").And.EndWith(".jpg").And.NotBe(firstKey);
        member.PhotoUpdatedUtc.Should().NotBeNull();
        _factory.Files.Stored.Keys.Should().Equal(member.PhotoKey);
        _factory.Files.Stored[member.PhotoKey!].Should().Equal(FakeImageProcessor.Jpeg, "the resized image is stored, not the upload");
        _factory.Files.Deleted.Should().Equal(firstKey);

        await using var opened = await Handler().OpenPhotoAsync(ana, _cancellationToken);
        opened.Should().NotBeNull();
        _factory.Audit.Entries.Last().Summary.Should().Be("Changed the photo of Ana.");
    }

    [Fact]
    public async Task A_photo_that_is_not_an_image_is_refused_and_nothing_is_stored()
    {
        var ana = await AddStaffAsync(_makati, "Ana");

        (await Handler().SetPhotoAsync(ana, new UploadedFile("me.jpg", "MZ really a program"u8.ToArray()), _cancellationToken)).Error.Should().Be(StaffHandler.PhotoRule);
        (await Handler().SetPhotoAsync(ana, new UploadedFile("me.pdf", FileTypesTests.PdfBytes), _cancellationToken)).Error.Should().Be(StaffHandler.PhotoRule);
        (await Handler().SetPhotoAsync(ana, new UploadedFile("big.jpg", [.. FileTypesTests.JpegBytes, .. new byte[StaffHandler.MaxPhotoBytes]]), _cancellationToken))
            .Error.Should().Be(StaffHandler.PhotoRule);

        _factory.Images.CanRead = false;
        (await Handler().SetPhotoAsync(ana, Photo(), _cancellationToken)).Error.Should().Be(StaffHandler.PhotoRule);

        _factory.Files.Stored.Should().BeEmpty();
        _store.Staff.Single().PhotoKey.Should().BeNull();
    }

    [Fact]
    public async Task Removing_a_photo_deletes_the_file()
    {
        var ana = await AddStaffAsync(_makati, "Ana");
        await Handler().SetPhotoAsync(ana, Photo(), _cancellationToken);

        (await Handler().RemovePhotoAsync(ana, _cancellationToken)).Succeeded.Should().BeTrue();

        _store.Staff.Single().PhotoKey.Should().BeNull();
        _factory.Files.Stored.Should().BeEmpty();
        (await Handler().OpenPhotoAsync(ana, _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task Without_a_signed_in_admin_nothing_is_listed_or_changed()
    {
        var ana = await AddStaffAsync(_makati, "Ana");
        _currentAdmin.Admin = null;

        (await Handler().ListAsync(_cancellationToken)).Staff.Should().BeEmpty();
        (await Handler().AddAsync(new StaffInput(_makati.Id, "Ben", null, []), _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().DeactivateAsync(ana, _cancellationToken)).Succeeded.Should().BeFalse();
    }

    private StaffHandler Handler() => _factory.Create();

    private void SignInAsManager() => _currentAdmin.Admin = new CurrentAdminInfo(_managerId, "Mark Manager", AccountKind.BranchManager);

    private async Task<Guid> AddStaffAsync(Branch branch, string name, params Guid[] serviceIds)
    {
        var result = await Handler().AddAsync(new StaffInput(branch.Id, name, null, serviceIds), _cancellationToken);
        result.Succeeded.Should().BeTrue();
        return result.Value;
    }

    private static UploadedFile Photo() => new("me.jpg", FileTypesTests.JpegBytes);
}
