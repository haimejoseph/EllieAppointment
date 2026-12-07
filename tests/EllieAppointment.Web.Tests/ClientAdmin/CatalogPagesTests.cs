using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Clients;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>
/// The services and staff pages over HTTP (their first, server-rendered view) and the staff photo address. The
/// dialogs call the handlers, which have their own tests.
/// </summary>
public sealed class CatalogPagesTests(WebAppFactory app)
{
    private static readonly byte[] _photo = [0xFF, 0xD8, 0xFF, 0xDB, 1, 2, 3];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_sees_services_and_staff_of_every_branch()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var cebu = await AddBranchAsync(client.Client.Id, "Cebu Branch");
        await AddServiceAndStaffAsync(client.Client.Id, MainBranch(client), "Haircut", "Ana Santos");
        await AddServiceAndStaffAsync(client.Client.Id, cebu, "Manicure", "Ben Cruz");
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/services\"").And.Contain("href=\"/admin/staff\"");
        (await browser.GetPageAsync("/admin/services")).Should().Contain("Add service").And.Contain("Haircut").And.Contain("Manicure").And.Contain("1 staff");
        (await browser.GetPageAsync("/admin/staff")).Should().Contain("Add staff").And.Contain("Ana Santos").And.Contain("Ben Cruz");
    }

    [Fact]
    public async Task A_branch_manager_sees_only_their_branchs_staff_and_no_services_page()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var cebu = await AddBranchAsync(client.Client.Id, "Cebu Branch");
        await AddServiceAndStaffAsync(client.Client.Id, MainBranch(client), "Haircut", "Ana Santos");
        await AddServiceAndStaffAsync(client.Client.Id, cebu, "Manicure", "Ben Cruz");
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        await AssignAsync(client.Client.Id, manager.Id, cebu);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/staff\"").And.NotContain("href=\"/admin/services\"");
        (await browser.GetPageAsync("/admin/staff")).Should().Contain("Ben Cruz").And.NotContain("Ana Santos");
        (await browser.RedirectOfAsync("/admin/services")).Should().StartWith("/account/access-denied");
    }

    [Fact]
    public async Task Owners_do_not_see_another_business_services_or_staff()
    {
        var mine = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        await AddServiceAndStaffAsync(other.Client.Id, MainBranch(other), "Secret service", "Secret Stylist");
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, mine.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin/services")).Should().NotContain("Secret service");
        (await browser.GetPageAsync("/admin/staff")).Should().NotContain("Secret Stylist");
    }

    [Fact]
    public async Task A_staff_photo_is_served_only_for_the_clients_own_staff()
    {
        var mine = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        var staffId = await AddServiceAndStaffAsync(mine.Client.Id, MainBranch(mine), "Haircut", "Ana Santos", withPhoto: true);
        var path = $"/media/staff/{staffId}";

        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, mine.Client.Id, withAuthenticator: true, _cancellationToken);
        using (var browser = new AdminBrowser(app))
        {
            await browser.SignInAsync(owner);
            using var response = await browser.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
            response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
            (await response.Content.ReadAsByteArrayAsync(_cancellationToken)).Should().Equal(_photo);
        }

        using (var site = app.CreateClientFor(mine.Hostname))
        {
            (await site.GetAsync(path, _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK, "the client's own site will show its staff");
        }

        using (var otherSite = app.CreateClientFor(other.Hostname))
        {
            (await otherSite.GetAsync(path, _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        var otherOwner = await TestAccounts.CreateAsync(app, AccountKind.Owner, other.Client.Id, withAuthenticator: true, _cancellationToken);
        using (var browser = new AdminBrowser(app))
        {
            await browser.SignInAsync(otherOwner);
            (await browser.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using var anonymous = new AdminBrowser(app);
        (await anonymous.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static Guid MainBranch(TestClient client) => client.MainBranchId;

    private async Task<Guid> AddBranchAsync(Guid clientId, string name)
    {
        var branch = new Branch(name, $"b{Guid.NewGuid():N}"[..12], DateTimeOffset.UtcNow);
        branch.AssignToClient(clientId);
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        context.Branches.Add(branch);
        await context.SaveChangesAsync(_cancellationToken);
        return branch.Id;
    }

    /// <summary>A service offered at the branch and a staff member there who performs it; returns the staff member's id.</summary>
    private async Task<Guid> AddServiceAndStaffAsync(Guid clientId, Guid branchId, string serviceName, string staffName, bool withPhoto = false)
    {
        var now = DateTimeOffset.UtcNow;
        var service = new Service(serviceName, 45, now);
        var member = new Staff(branchId, staffName, now);
        var offered = new BranchService(branchId, service.Id, now);
        var performs = new StaffService(member.Id, service.Id, now);
        foreach (var entity in new Domain.ClientOwnedEntity[] { service, member, offered, performs })
        {
            entity.AssignToClient(clientId);
        }

        if (withPhoto)
        {
            using var content = new MemoryStream(_photo);
            member.ReplacePhoto(await app.Services.GetRequiredService<IFileStorage>().SaveAsync(clientId, "staff", ".jpg", content, _cancellationToken), now);
        }

        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        context.AddRange(service, member, offered, performs);
        await context.SaveChangesAsync(_cancellationToken);
        return member.Id;
    }

    private async Task AssignAsync(Guid clientId, Guid userId, Guid branchId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        await scope.ServiceProvider.GetRequiredService<IBranchStore>().SetManagerBranchesAsync(userId, [branchId], _cancellationToken);
    }
}
