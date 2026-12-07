using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Domain.Tests.Branches;

public sealed class ClientBranchesTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);
    private static readonly Guid _clientId = Guid.CreateVersion7();

    [Fact]
    public void A_branch_is_added_within_the_limit()
    {
        var branches = Branches(limit: 2, "main");

        var added = branches.Add("Cebu", "cebu", _now);

        added.Succeeded.Should().BeTrue();
        added.Value!.ClientId.Should().Be(_clientId);
        branches.Added.Should().Equal(added.Value);
        branches.ActiveCount.Should().Be(2);
    }

    [Fact]
    public void The_branch_limit_counts_active_branches()
    {
        var branches = Branches(limit: 1, "main");

        branches.Add("Cebu", "cebu", _now).Error.Should().Contain("allows 1 active branch.");
    }

    [Fact]
    public void An_inactive_branch_does_not_count_and_cannot_come_back_over_the_limit()
    {
        var branches = Branches(limit: 2, "main", "cebu");
        var cebu = branches.Branches.Single(branch => branch.Slug == "cebu");
        branches.Deactivate(cebu.Id).Succeeded.Should().BeTrue();

        branches.Add("Davao", "davao", _now).Succeeded.Should().BeTrue();

        branches.Reactivate(cebu.Id).Error.Should().Contain("allows 2 active branches");
        cebu.IsActive.Should().BeFalse();
    }

    [Fact]
    public void The_last_active_branch_cannot_be_deactivated()
    {
        var branches = Branches(limit: 3, "main");

        branches.Deactivate(branches.Branches[0].Id).Error.Should().Contain("at least one active branch");
    }

    [Fact]
    public void Slugs_are_unique_within_the_client()
    {
        var branches = Branches(limit: 3, "main", "cebu");
        var cebu = branches.Branches.Single(branch => branch.Slug == "cebu");

        branches.Add("Main 2", "main", _now).Error.Should().Contain("already uses 'main'");
        branches.ChangeSlug(cebu.Id, "main").Succeeded.Should().BeFalse();
        branches.ChangeSlug(cebu.Id, "cebu").Succeeded.Should().BeTrue("a branch keeps its own slug");
        branches.ChangeSlug(cebu.Id, "Bad Slug").Error.Should().Contain("lowercase");
    }

    [Fact]
    public void Already_active_or_inactive_branches_are_normal_failures()
    {
        var branches = Branches(limit: 3, "main", "cebu");
        var main = branches.Branches[0];

        branches.Reactivate(main.Id).Succeeded.Should().BeFalse();
        branches.Deactivate(Guid.NewGuid()).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void A_branch_with_upcoming_appointments_stays_active()
    {
        var setup = Branches(limit: 3, "main", "cebu", "davao");
        var cebu = setup.Branches.Single(branch => branch.Slug == "cebu");
        var davao = setup.Branches.Single(branch => branch.Slug == "davao");
        var branches = new ClientBranches(_clientId, 3, setup.Branches, new Dictionary<Guid, int> { [cebu.Id] = 1 });

        branches.Deactivate(cebu.Id).Error.Should().Be("cebu has 1 upcoming appointment. Move or cancel it before deactivating the branch.");
        branches.Deactivate(davao.Id).Succeeded.Should().BeTrue();
        cebu.IsActive.Should().BeTrue();
    }

    private static ClientBranches Branches(int limit, params string[] slugs) =>
        new(_clientId, limit, slugs.Select(slug =>
        {
            var branch = new Branch(slug, slug, _now);
            branch.AssignToClient(_clientId);
            return branch;
        }));
}
