using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Catalog;

public sealed class ServiceCatalogTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 1, 0, 0, TimeSpan.Zero);
    private static readonly Guid _clientId = Guid.CreateVersion7();

    private readonly Branch _makati = NewBranch("Makati");
    private readonly Branch _cebu = NewBranch("Cebu");

    [Fact]
    public void A_service_is_bookable_when_on_at_the_branch_with_an_active_qualified_staff_member_there()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;

        catalog.OfferAt(haircut.Id, [_makati.Id], _now).Succeeded.Should().BeTrue();
        catalog.SetStaffServices(ana.Id, [haircut.Id], _now).Succeeded.Should().BeTrue();

        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeTrue();
        catalog.QualifiedStaff(_makati.Id, haircut.Id).Should().Equal(ana);
        catalog.BookableServices(_makati.Id).Should().Equal(haircut);
    }

    [Fact]
    public void A_service_switched_off_at_a_branch_is_not_bookable_there_even_with_staff()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;
        catalog.SetStaffServices(ana.Id, [haircut.Id], _now);

        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeFalse();
        catalog.BookableServices(_makati.Id).Should().BeEmpty();
    }

    [Fact]
    public void A_service_with_no_qualified_staff_at_the_branch_is_not_bookable()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;
        var color = catalog.AddService("Hair color", 120, _now).Value!;
        catalog.OfferAt(haircut.Id, [_makati.Id, _cebu.Id], _now);
        catalog.OfferAt(color.Id, [_makati.Id], _now);
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;
        catalog.SetStaffServices(ana.Id, [color.Id], _now);
        var ben = catalog.AddStaff(_cebu.Id, "Ben", _now).Value!;
        catalog.SetStaffServices(ben.Id, [color.Id], _now);

        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeFalse("Ana does not cut hair");
        catalog.IsBookable(_cebu.Id, color.Id).Should().BeFalse("color is off in Cebu, though Ben does it");
        catalog.IsBookable(_makati.Id, color.Id).Should().BeTrue();
    }

    [Fact]
    public void Inactive_staff_services_and_branches_make_a_service_unbookable()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;
        catalog.OfferAt(haircut.Id, [_makati.Id], _now);
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;
        catalog.SetStaffServices(ana.Id, [haircut.Id], _now);

        catalog.DeactivateStaff(ana.Id).Succeeded.Should().BeTrue();
        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeFalse();
        catalog.ReactivateStaff(ana.Id).Succeeded.Should().BeTrue();

        catalog.DeactivateService(haircut.Id).Succeeded.Should().BeTrue();
        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeFalse();
        catalog.ReactivateService(haircut.Id).Succeeded.Should().BeTrue();
        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeTrue();

        var catalogWithClosedBranch = Catalog(branches: [_cebu, Inactive(NewBranch("Davao"))]);
        var davao = catalogWithClosedBranch.Branches[1];
        var massage = catalogWithClosedBranch.AddService("Massage", 60, _now).Value!;
        catalogWithClosedBranch.OfferAt(massage.Id, [davao.Id], _now);
        var carla = catalogWithClosedBranch.AddStaff(davao.Id, "Carla", _now).Value!;
        catalogWithClosedBranch.SetStaffServices(carla.Id, [massage.Id], _now);
        catalogWithClosedBranch.IsBookable(davao.Id, massage.Id).Should().BeFalse();
    }

    [Fact]
    public void Moving_a_staff_member_makes_them_count_at_the_new_branch_only()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;
        catalog.OfferAt(haircut.Id, [_makati.Id, _cebu.Id], _now);
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;
        catalog.SetStaffServices(ana.Id, [haircut.Id], _now);

        catalog.MoveStaff(ana.Id, _cebu.Id).Succeeded.Should().BeTrue();

        catalog.IsBookable(_makati.Id, haircut.Id).Should().BeFalse();
        catalog.IsBookable(_cebu.Id, haircut.Id).Should().BeTrue();
    }

    [Fact]
    public void Links_to_unknown_branches_services_or_staff_are_refused()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;

        catalog.OfferAt(haircut.Id, [Guid.NewGuid()], _now).Error.Should().Contain("branch no longer exists");
        catalog.OfferAt(Guid.NewGuid(), [_makati.Id], _now).Error.Should().Contain("service no longer exists");
        catalog.AddStaff(Guid.NewGuid(), "Ben", _now).Error.Should().Contain("branch no longer exists");
        catalog.MoveStaff(ana.Id, Guid.NewGuid()).Error.Should().Contain("branch no longer exists");
        catalog.SetStaffServices(ana.Id, [Guid.NewGuid()], _now).Error.Should().Contain("service no longer exists");
        catalog.SetStaffServices(Guid.NewGuid(), [haircut.Id], _now).Error.Should().Contain("staff member no longer exists");
        catalog.ServicesOf(ana.Id).Should().BeEmpty();
    }

    [Fact]
    public void The_staff_limit_counts_active_staff_when_adding_and_reactivating()
    {
        var catalog = Catalog(staffLimit: 2);
        var ana = catalog.AddStaff(_makati.Id, "Ana", _now).Value!;
        catalog.AddStaff(_makati.Id, "Ben", _now).Succeeded.Should().BeTrue();

        catalog.AddStaff(_cebu.Id, "Carla", _now).Error.Should().Contain("allows 2 active staff");

        catalog.DeactivateStaff(ana.Id).Succeeded.Should().BeTrue();
        catalog.AddStaff(_cebu.Id, "Carla", _now).Succeeded.Should().BeTrue();
        catalog.ReactivateStaff(ana.Id).Error.Should().Contain("allows 2 active staff");
        catalog.ActiveStaffCount.Should().Be(2);
    }

    [Fact]
    public void Without_a_staff_limit_any_number_of_staff_can_be_added()
    {
        var catalog = Catalog(staffLimit: null);

        for (var index = 0; index < 30; index++)
        {
            catalog.AddStaff(_makati.Id, $"Staff {index}", _now).Succeeded.Should().BeTrue();
        }
    }

    [Fact]
    public void Replacing_links_adds_and_removes_only_what_changed()
    {
        var haircut = WithClient(new Service("Haircut", 45, _now));
        var color = WithClient(new Service("Hair color", 120, _now));
        var ana = WithClient(new Staff(_makati.Id, "Ana", _now));
        var savedSkill = WithClient(new StaffService(ana.Id, haircut.Id, _now));
        var savedOffer = WithClient(new BranchService(_makati.Id, haircut.Id, _now));
        var catalog = new ServiceCatalog(_clientId, null, [_makati, _cebu], [haircut, color], [savedOffer], [ana], [savedSkill]);

        catalog.SetStaffServices(ana.Id, [color.Id], _now);
        catalog.OfferAt(haircut.Id, [_makati.Id, _cebu.Id], _now);

        catalog.Removed.Should().Equal(savedSkill);
        catalog.Added.Should().HaveCount(2).And.AllSatisfy(entity => entity.ClientId.Should().Be(_clientId));
        catalog.ServicesOf(ana.Id).Should().Equal(color.Id);
        catalog.BranchesOffering(haircut.Id).Should().BeEquivalentTo([_makati.Id, _cebu.Id]);
    }

    [Fact]
    public void A_link_added_and_removed_in_the_same_change_is_never_saved()
    {
        var catalog = Catalog();
        var haircut = catalog.AddService("Haircut", 45, _now).Value!;

        catalog.OfferAt(haircut.Id, [_makati.Id], _now);
        catalog.OfferAt(haircut.Id, [], _now);

        catalog.Added.Should().Equal(haircut);
        catalog.Removed.Should().BeEmpty();
    }

    [Fact]
    public void Rows_of_another_client_cannot_be_part_of_the_catalog()
    {
        var foreign = new Service("Haircut", 45, _now);
        foreign.AssignToClient(Guid.CreateVersion7());

        var create = () => new ServiceCatalog(_clientId, null, [_makati], [foreign], [], [], []);

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Staff_with_upcoming_appointments_can_be_neither_deactivated_nor_moved()
    {
        var setup = Catalog();
        var ana = setup.AddStaff(_makati.Id, "Ana", _now).Value!;
        var bea = setup.AddStaff(_makati.Id, "Bea", _now).Value!;
        var catalog = new ServiceCatalog(_clientId, null, [_makati, _cebu], [], [], [ana, bea], [], new Dictionary<Guid, int> { [ana.Id] = 2 });

        catalog.DeactivateStaff(ana.Id).Error.Should().Be("Ana has 2 upcoming appointments. Reassign or cancel them before deactivating them.");
        catalog.MoveStaff(ana.Id, _cebu.Id).Error.Should().Contain("Ana has 2 upcoming appointments").And.Contain("moving them to another branch");
        catalog.MoveStaff(ana.Id, _makati.Id).Succeeded.Should().BeTrue("staying at the same branch is not a move");
        catalog.DeactivateStaff(bea.Id).Succeeded.Should().BeTrue();
        ana.IsActive.Should().BeTrue();
        ana.BranchId.Should().Be(_makati.Id);
    }

    private ServiceCatalog Catalog(int? staffLimit = null, Branch[]? branches = null) =>
        new(_clientId, staffLimit, branches ?? [_makati, _cebu], [], [], [], []);

    private static Branch NewBranch(string name) => WithClient(new Branch(name, Slugs.FromName(name), _now));

    private static Branch Inactive(Branch branch)
    {
        var branches = new ClientBranches(_clientId, 5, [branch, NewBranch("Other")]);
        branches.Deactivate(branch.Id).Succeeded.Should().BeTrue();
        return branch;
    }

    private static T WithClient<T>(T entity)
        where T : ClientOwnedEntity
    {
        entity.AssignToClient(_clientId);
        return entity;
    }
}
