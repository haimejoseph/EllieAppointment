using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Clients;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>
/// The hours page over HTTP (its first, server-rendered view): which branch it shows to whom. The forms and dialogs
/// call the schedule handlers, which have their own tests.
/// </summary>
public sealed class SchedulePagesTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_sees_the_hours_of_any_branch()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var cebu = await AddBranchAsync(client.Client.Id, "Cebu Branch");
        await CloseAsync(client.Client.Id, cebu, "Cebu fiesta");
        await SetHoursAsync(client.Client.Id, cebu);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/hours\"");
        (await browser.GetPageAsync("/admin/hours")).Should().Contain("Opening hours of Cebu Branch", "branches are listed by name");
        (await browser.GetPageAsync($"/admin/hours?branch={client.MainBranchId}")).Should()
            .Contain("Opening hours of Main").And.Contain("No opening hours yet").And.NotContain("Cebu fiesta");
        (await browser.GetPageAsync($"/admin/hours?branch={cebu}")).Should()
            .Contain("Opening hours of Cebu Branch").And.Contain("Cebu fiesta").And.NotContain("No opening hours yet")
            .And.Contain("Appointment rules").And.Contain("Check free times");
    }

    [Fact]
    public async Task A_branch_manager_sees_only_their_branchs_hours()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var cebu = await AddBranchAsync(client.Client.Id, "Cebu Branch");
        await CloseAsync(client.Client.Id, client.MainBranchId, "Main renovation");
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        await AssignAsync(client.Client.Id, manager.Id, cebu);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/hours\"");
        (await browser.GetPageAsync("/admin/hours")).Should().Contain("Opening hours of Cebu Branch");
        (await browser.GetPageAsync($"/admin/hours?branch={client.MainBranchId}")).Should()
            .Contain("Opening hours of Cebu Branch", "a branch that is not theirs falls back to their own")
            .And.NotContain("Main renovation");
    }

    [Fact]
    public async Task A_branch_manager_without_branches_is_told_to_ask_the_owner()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin/hours")).Should().Contain("No branches are assigned to you yet").And.NotContain("Opening hours of");
    }

    [Fact]
    public async Task Owners_do_not_see_another_business_hours()
    {
        var mine = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        await CloseAsync(other.Client.Id, other.MainBranchId, "Secret holiday");
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, mine.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync($"/admin/hours?branch={other.MainBranchId}")).Should()
            .Contain("Opening hours of Main").And.NotContain("Secret holiday");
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

    private Task CloseAsync(Guid clientId, Guid branchId, string reason) =>
        ChangeScheduleAsync(clientId, (schedule, now) =>
        {
            var date = schedule.Today(now).AddDays(10);
            return schedule.CloseBranches([branchId], new DateRange(date, date), reason, now);
        });

    private Task SetHoursAsync(Guid clientId, Guid branchId) =>
        ChangeScheduleAsync(clientId, (schedule, now) =>
            schedule.SetOpeningHours(branchId, WeeklyHours.From([new WeeklyRange(DayOfWeek.Monday, TimeOfDayRange.Parse("09:00", "17:00"))]), now));

    private async Task ChangeScheduleAsync(Guid clientId, Func<ClientSchedule, DateTimeOffset, Result> change)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var result = await scope.ServiceProvider.GetRequiredService<IScheduleStore>().UpdateAsync(schedule => change(schedule, now), _cancellationToken);
        result.Succeeded.Should().BeTrue(result.Error);
    }

    private async Task AssignAsync(Guid clientId, Guid userId, Guid branchId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        await scope.ServiceProvider.GetRequiredService<IBranchStore>().SetManagerBranchesAsync(userId, [branchId], _cancellationToken);
    }
}
