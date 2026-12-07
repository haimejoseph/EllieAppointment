using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Catalog;

/// <summary>The catalog is loaded and saved inside one client's data, with the client's staff limit.</summary>
public sealed class CatalogStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Services_staff_and_links_are_saved_for_the_current_client_and_read_back()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<ICatalogStore>(client.Id);
        var branchId = (await store.LoadAsync(_cancellationToken))!.Catalog.Branches.Single().Id;

        var saved = await store.UpdateAsync(catalog =>
        {
            var service = catalog.AddService("Haircut", 45, DataAccess.Now).Value!;
            service.SetPrice(350m);
            catalog.OfferAt(service.Id, [branchId], DataAccess.Now);
            var member = catalog.AddStaff(branchId, "Ana", DataAccess.Now).Value!;
            member.ReplacePhoto($"{client.Id}/staff/{Guid.NewGuid():N}.jpg", DataAccess.Now);
            return catalog.SetStaffServices(member.Id, [service.Id], DataAccess.Now);
        }, _cancellationToken);

        saved.Succeeded.Should().BeTrue();
        var loaded = (await data.ForClient<ICatalogStore>(client.Id).LoadAsync(_cancellationToken))!;
        loaded.Currency.Should().Be("PHP");
        var haircut = loaded.Catalog.Services.Single();
        haircut.Price.Should().Be(350m);
        loaded.Catalog.IsBookable(branchId, haircut.Id).Should().BeTrue();
        var ana = loaded.Catalog.StaffMembers.Single();
        (await store.FindPhotoKeyAsync(ana.Id, _cancellationToken)).Should().Be(ana.PhotoKey).And.StartWith($"{client.Id}/staff/");

        var otherStore = data.ForClient<ICatalogStore>(other.Id);
        (await otherStore.LoadAsync(_cancellationToken))!.Catalog.Services.Should().BeEmpty();
        (await otherStore.FindPhotoKeyAsync(ana.Id, _cancellationToken)).Should().BeNull("another client's staff are never found");
    }

    [Fact]
    public async Task Switching_a_link_off_deletes_its_row()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var store = data.ForClient<ICatalogStore>(client.Id);

        (await store.UpdateAsync(catalog => catalog.OfferAt(saved.ServiceId, [], DataAccess.Now), _cancellationToken)).Succeeded.Should().BeTrue();
        (await store.UpdateAsync(catalog => catalog.SetStaffServices(saved.StaffId, [], DataAccess.Now), _cancellationToken)).Succeeded.Should().BeTrue();

        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.BranchServices.CountAsync(link => link.ClientId == client.Id, _cancellationToken)).Should().Be(0);
        (await system.StaffServices.CountAsync(link => link.ClientId == client.Id, _cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task A_refused_change_saves_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<ICatalogStore>(client.Id);

        var refused = await store.UpdateAsync(catalog =>
        {
            catalog.AddService("Haircut", 45, DataAccess.Now);
            return Result.Failure("No.");
        }, _cancellationToken);

        refused.Error.Should().Be("No.");
        (await store.LoadAsync(_cancellationToken))!.Catalog.Services.Should().BeEmpty();
    }

    [Fact]
    public async Task The_staff_limit_comes_from_the_clients_own_record()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            (await system.Clients.SingleAsync(saved => saved.Id == client.Id, _cancellationToken)).SetStaffLimit(1);
            await system.SaveChangesAsync(_cancellationToken);
        }

        await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var store = data.ForClient<ICatalogStore>(client.Id);
        var branchId = (await store.LoadAsync(_cancellationToken))!.Catalog.Branches.Single().Id;

        var refused = await store.UpdateAsync(catalog => catalog.AddStaff(branchId, "Ben", DataAccess.Now), _cancellationToken);

        refused.Error.Should().Contain("allows 1 active staff");
    }

    [Fact]
    public async Task Without_a_client_nothing_is_loaded_or_changed()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var store = data.ForClient<ICatalogStore>(null);

        (await store.LoadAsync(_cancellationToken)).Should().BeNull();
        (await store.UpdateAsync(_ => Result.Success, _cancellationToken)).Succeeded.Should().BeFalse();
        (await store.FindPhotoKeyAsync(saved.StaffId, _cancellationToken)).Should().BeNull();
    }
}
