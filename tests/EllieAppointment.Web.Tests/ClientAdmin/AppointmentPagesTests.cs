using System.Globalization;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Clients;
using EllieAppointment.Web.Tests.Site;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>
/// The calendar and appointment list over HTTP (their first, server-rendered view): what each admin sees. The dialogs
/// call <c>AppointmentsHandler</c>, which has its own tests.
/// </summary>
public sealed class AppointmentPagesTests(WebAppFactory app)
{
    private static readonly TimeZoneInfo _manila = LocalTimes.Zone("Asia/Manila");
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_sees_appointments_in_the_list_and_on_the_calendar()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var start = Tomorrow(10);
        await TestSites.BookAsync(app, site, site.AnaId, start, "Juan dela Cruz", _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/calendar\"").And.Contain("href=\"/admin/appointments\"").And.Contain("href=\"/admin/customers\"");
        (await browser.GetPageAsync("/admin/customers")).Should().Contain("Juan dela Cruz");
        (await browser.GetPageAsync("/admin/appointments?upcoming=true")).Should()
            .Contain("Juan dela Cruz").And.Contain("Haircut").And.Contain("Ana Santos").And.Contain("Confirmed").And.Contain("New appointment");
        (await browser.GetPageAsync($"/admin/calendar?date={LocalDate(start)}")).Should()
            .Contain("Juan dela Cruz").And.Contain("Ana Santos").And.Contain("Ben Cruz", "each active staff member has a column")
            .And.Contain("Asia/Manila");
        (await browser.GetPageAsync($"/admin/calendar?date={LocalDate(start)}&view=week")).Should().Contain("Juan dela Cruz");
        (await browser.GetPageAsync($"/admin/calendar?date={LocalDate(start.AddDays(1))}")).Should().NotContain("Juan dela Cruz");
    }

    [Fact]
    public async Task A_branch_manager_sees_only_their_branchs_appointments()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var cebu = await TestSites.AddBranchAsync(app, site, "Cebu Branch", "cebu", _cancellationToken);
        var start = Tomorrow(11);
        await TestSites.BookAsync(app, site, site.AnaId, start, "Main Customer", _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        await AssignAsync(site.Test.Client.Id, manager.Id, cebu);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin/appointments?upcoming=true")).Should().NotContain("Main Customer").And.Contain("No appointments match");
        (await browser.GetPageAsync("/admin/customers")).Should().NotContain("Main Customer").And.Contain("No customers yet");
        (await browser.GetPageAsync($"/admin/appointments?upcoming=true&branch={site.Test.MainBranchId}")).Should().NotContain("Main Customer");
        (await browser.GetPageAsync($"/admin/calendar?date={LocalDate(start)}&branch={site.Test.MainBranchId}")).Should()
            .NotContain("Main Customer").And.Contain("Dina Lopez", "a branch that is not theirs falls back to their own");
    }

    [Fact]
    public async Task A_branch_manager_without_branches_is_told_to_ask_the_owner()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin/appointments")).Should().Contain("No branches are assigned to you yet");
        (await browser.GetPageAsync("/admin/calendar")).Should().Contain("No branches are assigned to you yet");
    }

    private static DateTimeOffset Tomorrow(int hour)
    {
        var tomorrow = LocalTimes.DateOf(_manila, DateTimeOffset.UtcNow).AddDays(1);
        return LocalTimes.ToUtc(_manila, tomorrow, hour * 60);
    }

    private static string LocalDate(DateTimeOffset utc) => LocalTimes.DateOf(_manila, utc).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task AssignAsync(Guid clientId, Guid userId, Guid branchId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        await scope.ServiceProvider.GetRequiredService<IBranchStore>().SetManagerBranchesAsync(userId, [branchId], _cancellationToken);
    }
}
