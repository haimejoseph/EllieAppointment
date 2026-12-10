using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.SuperAdmin;

public sealed class ClientAdministrationStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_client_is_saved_with_its_address_and_branch_and_read_back()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (client, domain, branch) = NewClient("Bella Salon");

        (await store.AddAsync(client, domain, branch, ThemeFor(client), _cancellationToken)).Succeeded.Should().BeTrue();

        var details = await store.GetAsync(client.Id, _cancellationToken);
        details!.Name.Should().Be("Bella Salon");
        details.Domains.Should().Equal(new ClientDomainInfo(domain.Id, domain.Hostname, true, true));
        details.Branches.Should().Equal(new BranchInfo(branch.Id, "Main", "main", true));
        (await store.IsSlugTakenAsync(client.Slug, _cancellationToken)).Should().BeTrue();
        (await store.FindHostnameOwnerAsync(domain.Hostname, _cancellationToken)).Should().Be(client.Id);
    }

    [Fact]
    public async Task A_taken_slug_is_a_normal_failure_from_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (first, firstDomain, firstBranch) = NewClient("First");
        await store.AddAsync(first, firstDomain, firstBranch, ThemeFor(first), _cancellationToken);

        var copy = new Client("Copy", first.Slug, DataAccess.Now);
        var copyDomain = new ClientDomain($"copy-{Guid.NewGuid():N}.localhost", DataAccess.Now, isPrimary: true, isVerified: true);
        copyDomain.AssignToClient(copy.Id);
        var copyBranch = new Branch("Main", "main", DataAccess.Now);
        copyBranch.AssignToClient(copy.Id);

        var result = await store.AddAsync(copy, copyDomain, copyBranch, ThemeFor(copy), _cancellationToken);

        result.Error.Should().Contain("just taken");
        (await store.GetAsync(copy.Id, _cancellationToken)).Should().BeNull("nothing of the failed client is saved");
    }

    [Fact]
    public async Task The_list_searches_names_slugs_and_hostnames_and_filters_by_status()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var marker = Guid.NewGuid().ToString("N")[..10];
        var (bella, bellaDomain, bellaBranch) = NewClient($"Bella {marker}");
        var (dental, dentalDomain, dentalBranch) = NewClient($"Dental {marker}");
        await store.AddAsync(bella, bellaDomain, bellaBranch, ThemeFor(bella), _cancellationToken);
        await store.AddAsync(dental, dentalDomain, dentalBranch, ThemeFor(dental), _cancellationToken);
        await store.UpdateAsync(dental.Id, (client, _) => client.ChangeStatus(ClientStatus.Suspended, DateTimeOffset.UtcNow), _cancellationToken);

        (await store.ListAsync(marker, null, _cancellationToken)).Select(summary => summary.Id).Should().BeEquivalentTo([bella.Id, dental.Id]);
        (await store.ListAsync(marker, ClientStatus.Suspended, _cancellationToken)).Select(summary => summary.Id).Should().Equal(dental.Id);
        (await store.ListAsync(bella.Slug, null, _cancellationToken)).Select(summary => summary.Id).Should().Equal(bella.Id);
        (await store.ListAsync(dentalDomain.Hostname.ToUpperInvariant(), null, _cancellationToken)).Select(summary => summary.Id).Should().Equal(dental.Id);

        var summary = (await store.ListAsync(bella.Slug, null, _cancellationToken)).Single();
        summary.Should().Be(new ClientSummary(
            bella.Id, bella.Name, bella.Slug, ClientStatus.Active, bellaDomain.Hostname, 1, 1, bella.CreatedUtc, bella.PaidUntil,
            bella.SubscriptionOn(bella.LocalDate(DateTimeOffset.UtcNow))));
    }

    [Fact]
    public async Task Search_text_is_not_a_pattern()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();

        (await store.ListAsync("%", null, _cancellationToken)).Should().BeEmpty();
        (await store.ListAsync("_", null, _cancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task An_update_is_saved_only_when_it_succeeds()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (client, domain, branch) = NewClient("Bella");
        await store.AddAsync(client, domain, branch, ThemeFor(client), _cancellationToken);

        var refused = await store.UpdateAsync(client.Id, (loaded, usage) =>
        {
            usage.Should().Be(new ClientUsage(ActiveBranches: 1, ActiveStaff: 0));
            loaded.Rename("Not saved");
            return Result.Failure("No.");
        }, _cancellationToken);
        var saved = await store.UpdateAsync(client.Id, (loaded, _) =>
        {
            loaded.Rename("Saved");
            return Result.Success;
        }, _cancellationToken);

        refused.Error.Should().Be("No.");
        saved.Succeeded.Should().BeTrue();
        (await store.GetAsync(client.Id, _cancellationToken))!.Name.Should().Be("Saved");
    }

    [Fact]
    public async Task Hostname_changes_are_saved_together()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (client, domain, branch) = NewClient("Bella");
        await store.AddAsync(client, domain, branch, ThemeFor(client), _cancellationToken);
        var custom = $"{Guid.NewGuid():N}.example.com";

        await store.UpdateDomainsAsync(client.Id, domains => domains.Add(custom, DataAccess.Now), _cancellationToken);
        var customId = (await store.GetAsync(client.Id, _cancellationToken))!.Domains.Single(info => info.Hostname == custom).Id;
        await store.UpdateDomainsAsync(client.Id, domains => domains.Verify(customId), _cancellationToken);
        await store.UpdateDomainsAsync(client.Id, domains => domains.MakePrimary(customId), _cancellationToken);
        await store.UpdateDomainsAsync(client.Id, domains => domains.Remove(domain.Id), _cancellationToken);

        (await store.GetAsync(client.Id, _cancellationToken))!.Domains.Should().Equal(new ClientDomainInfo(customId, custom, true, true));
    }

    [Fact]
    public async Task The_main_address_can_move_back_and_forth()
    {
        // Repeated, because the order in which the two rows are written is not fixed.
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (client, domain, branch) = NewClient("Bella");
        await store.AddAsync(client, domain, branch, ThemeFor(client), _cancellationToken);
        var custom = $"{Guid.NewGuid():N}.example.com";
        await store.UpdateDomainsAsync(client.Id, domains => domains.Add(custom, DataAccess.Now), _cancellationToken);
        var customId = (await store.GetAsync(client.Id, _cancellationToken))!.Domains.Single(info => info.Hostname == custom).Id;
        await store.UpdateDomainsAsync(client.Id, domains => domains.Verify(customId), _cancellationToken);

        for (var round = 0; round < 10; round++)
        {
            var target = round % 2 == 0 ? customId : domain.Id;

            (await store.UpdateDomainsAsync(client.Id, domains => domains.MakePrimary(target), _cancellationToken)).Succeeded.Should().BeTrue();

            (await store.GetAsync(client.Id, _cancellationToken))!.Domains.Single(info => info.IsPrimary).Id.Should().Be(target);
        }
    }

    [Fact]
    public async Task A_hostname_another_client_took_in_the_meantime_is_a_normal_failure()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (bella, bellaDomain, bellaBranch) = NewClient("Bella");
        var (other, otherDomain, otherBranch) = NewClient("Other");
        await store.AddAsync(bella, bellaDomain, bellaBranch, ThemeFor(bella), _cancellationToken);
        await store.AddAsync(other, otherDomain, otherBranch, ThemeFor(other), _cancellationToken);

        var result = await store.UpdateDomainsAsync(bella.Id, domains => domains.Add(otherDomain.Hostname, DataAccess.Now), _cancellationToken);

        result.Error.Should().Contain("just taken");
    }

    [Fact]
    public async Task Changes_to_a_missing_client_are_normal_failures()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();

        (await store.UpdateAsync(Guid.NewGuid(), (_, _) => Result.Success, _cancellationToken)).Succeeded.Should().BeFalse();
        (await store.UpdateDomainsAsync(Guid.NewGuid(), _ => Result.Success, _cancellationToken)).Succeeded.Should().BeFalse();
        (await store.GetAsync(Guid.NewGuid(), _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task The_branch_limit_is_stored()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var (client, domain, branch) = NewClient("Bella", branchLimit: 5);

        await store.AddAsync(client, domain, branch, ThemeFor(client), _cancellationToken);

        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Clients.SingleAsync(loaded => loaded.Id == client.Id, _cancellationToken)).BranchLimit.Should().Be(5);
    }

    [Fact]
    public async Task Overdue_clients_are_flagged_once_and_shown_as_overdue()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var store = data.Get<IClientAdministrationStore>();
        var longAgo = new DateTimeOffset(2020, 1, 10, 3, 0, 0, TimeSpan.Zero);
        var (late, lateDomain, lateBranch) = NewClient("Late", createdUtc: longAgo);
        var (suspended, suspendedDomain, suspendedBranch) = NewClient("Suspended", createdUtc: longAgo);
        await store.AddAsync(late, lateDomain, lateBranch, ThemeFor(late), _cancellationToken);
        await store.AddAsync(suspended, suspendedDomain, suspendedBranch, ThemeFor(suspended), _cancellationToken);
        await store.UpdateAsync(suspended.Id, (client, _) => client.ChangeStatus(ClientStatus.Suspended, DateTimeOffset.UtcNow), _cancellationToken);
        var checkTime = longAgo.AddDays(60);

        var flagged = await store.FlagOverdueAsync(checkTime, _cancellationToken);

        flagged.Should().ContainSingle(client => client.Id == late.Id).Which.PaidUntil.Should().Be(new DateOnly(2020, 1, 24));
        flagged.Should().NotContain(client => client.Id == suspended.Id);
        (await store.FlagOverdueAsync(checkTime, _cancellationToken)).Should().NotContain(client => client.Id == late.Id);

        await using var system = await data.SystemAsync(_cancellationToken);
        var saved = await system.Clients.SingleAsync(client => client.Id == late.Id, _cancellationToken);
        saved.OverdueFlaggedOn.Should().Be(new DateOnly(2020, 3, 10));
        saved.Status.Should().Be(ClientStatus.Active);
        (await store.GetAsync(late.Id, _cancellationToken))!.Subscription.Should().Be(SubscriptionState.Overdue);
    }

    private static (Client Client, ClientDomain Domain, Branch Branch) NewClient(string name, int branchLimit = 1, DateTimeOffset? createdUtc = null)
    {
        var slug = $"c{Guid.NewGuid():N}"[..20];
        var client = new Client(name, slug, createdUtc ?? DataAccess.Now, branchLimit: branchLimit);
        var domain = new ClientDomain($"{slug}.localhost", DataAccess.Now, isPrimary: true, isVerified: true);
        domain.AssignToClient(client.Id);
        var branch = new Branch("Main", "main", DataAccess.Now);
        branch.AssignToClient(client.Id);
        return (client, domain, branch);
    }

    private static ClientTheme ThemeFor(Client client)
    {
        var theme = new ClientTheme(SiteDesign.Fresh, DataAccess.Now);
        theme.AssignToClient(client.Id);
        return theme;
    }
}
