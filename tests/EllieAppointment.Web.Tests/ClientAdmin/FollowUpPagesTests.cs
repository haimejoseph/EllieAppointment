using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Clients;
using EllieAppointment.Web.Tests.Site;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>The follow-up page and its CSV over HTTP: who sees which entries.</summary>
public sealed class FollowUpPagesTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_sees_messages_and_downloads_them_as_csv()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await AddMessageAsync(site.Test.Client.Id, site.Test.MainBranchId, "Pedro Reyes");
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/follow-ups\"");
        (await browser.GetPageAsync("/admin/follow-ups")).Should().Contain("Pedro Reyes").And.Contain("Contact message").And.Contain("12 months");

        using var csv = await browser.GetAsync(ExportPath());

        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        (await csv.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("Received,Kind,Branch").And.Contain("Pedro Reyes");
    }

    [Fact]
    public async Task A_branch_manager_sees_and_exports_only_their_branchs_entries()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var cebu = await TestSites.AddBranchAsync(app, site, "Cebu Branch", "cebu", _cancellationToken);
        await AddMessageAsync(site.Test.Client.Id, site.Test.MainBranchId, "Main Person");
        await AddMessageAsync(site.Test.Client.Id, cebu, "Cebu Person");
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        await AssignAsync(site.Test.Client.Id, manager.Id, cebu);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin/follow-ups")).Should().Contain("Cebu Person").And.NotContain("Main Person");
        using var csv = await browser.GetAsync($"{ExportPath()}&branch={site.Test.MainBranchId}");
        (await csv.Content.ReadAsStringAsync(_cancellationToken)).Should().NotContain("Main Person");
    }

    [Fact]
    public async Task The_csv_needs_a_signed_in_admin()
    {
        using var browser = new AdminBrowser(app);

        using var csv = await browser.GetAsync(ExportPath());

        csv.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }

    private static string ExportPath()
    {
        var today = DateTimeOffset.UtcNow;
        return $"/admin/follow-ups/export.csv?from={today.AddDays(-7):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}";
    }

    private async Task AddMessageAsync(Guid clientId, Guid branchId, string name)
    {
        var inquiry = Inquiry.ForMessage(branchId, name, "person@example.com", null, "Do you do color?", DateTimeOffset.UtcNow);
        inquiry.AssignToClient(clientId);
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        context.Inquiries.Add(inquiry);
        await context.SaveChangesAsync(_cancellationToken);
    }

    private async Task AssignAsync(Guid clientId, Guid userId, Guid branchId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        await scope.ServiceProvider.GetRequiredService<IBranchStore>().SetManagerBranchesAsync(userId, [branchId], _cancellationToken);
    }
}
