using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Clients;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>Owners and branch managers over HTTP: what each can open, and what a manager sees.</summary>
public sealed class BranchManagerAccessTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_branch_manager_sees_only_their_own_branches()
    {
        var client = await TestClients.CreateAsync(app, "Demo Dental", verified: true, _cancellationToken);
        var cebu = await AddBranchAsync(client.Client.Id, "Cebu Branch");
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        await AssignAsync(client.Client.Id, manager.Id, cebu);
        using var browser = new AdminBrowser(app);

        await browser.SignInAsync(manager);

        var home = await browser.GetPageAsync("/admin");
        home.Should().Contain("Demo Dental").And.Contain("Cebu Branch").And.NotContain(">Main");
    }

    [Theory]
    [InlineData("/admin/branches")]
    [InlineData("/admin/managers")]
    public async Task A_branch_manager_cannot_open_owner_pages(string path)
    {
        var client = await TestClients.CreateAsync(app, "Demo Dental", verified: true, _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.RedirectOfAsync(path)).Should().StartWith("/account/access-denied");
    }

    [Fact]
    public async Task The_owner_opens_branches_and_managers_and_sees_every_branch()
    {
        var client = await TestClients.CreateAsync(app, "Demo Dental", verified: true, _cancellationToken);
        await AddBranchAsync(client.Client.Id, "Cebu Branch");
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("Cebu Branch").And.Contain("Main");
        (await browser.GetPageAsync("/admin/branches")).Should().Contain("Add branch").And.Contain("Cebu Branch");
        (await browser.GetPageAsync("/admin/managers")).Should().Contain("Invite a branch manager");
    }

    [Fact]
    public async Task Owners_do_not_see_another_business_branches()
    {
        var mine = await TestClients.CreateAsync(app, "Demo Dental", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Clinic", verified: true, _cancellationToken);
        await AddBranchAsync(other.Client.Id, "Secret Branch");
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, mine.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin/branches")).Should().NotContain("Secret Branch");
    }

    [Fact]
    public async Task Removing_a_branch_manager_ends_their_session()
    {
        using var checkingEveryRequest = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero)));
        var client = await TestClients.CreateAsync(app, "Demo Dental", verified: true, _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(checkingEveryRequest);
        await browser.SignInAsync(manager);
        (await browser.GetPageAsync("/admin")).Should().Contain("Demo Dental");

        await using (var scope = app.Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<IAdminAccounts>().RemoveAsync(manager.Id, _cancellationToken)).Succeeded.Should().BeTrue();
        }

        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/admin/login");
    }

    private async Task<Guid> AddBranchAsync(Guid clientId, string name)
    {
        var branch = new Branch(name, $"b{Guid.NewGuid():N}"[..12], DateTimeOffset.UtcNow);
        branch.AssignToClient(clientId);
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        context.Branches.Add(branch);
        await context.SaveChangesAsync(_cancellationToken);
        return branch.Id;
    }

    /// <summary>Through the client's own data access, as the owner's screen does.</summary>
    private async Task AssignAsync(Guid clientId, Guid userId, Guid branchId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        await scope.ServiceProvider.GetRequiredService<IBranchStore>().SetManagerBranchesAsync(userId, [branchId], _cancellationToken);
    }
}
