using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.SuperAdmin;

public sealed class SuperHomeTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_super_admin_sees_how_many_emails_went_out_today()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);

        (await browser.GetPageAsync("/super")).Should().Contain("Sent today (UTC)").And.Contain("Waiting to be sent").And.Contain("Failed in the last 7 days");
    }

    [Fact]
    public async Task Cancelled_clients_past_the_kept_period_are_listed_and_can_be_erased()
    {
        var due = await CancelledClientAsync("Old Spa", DateTimeOffset.UtcNow.AddDays(-91));
        var recent = await CancelledClientAsync("Recent Spa", DateTimeOffset.UtcNow.AddDays(-10));
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);

        var home = await browser.GetPageAsync("/super");
        home.Should().Contain("Cancelled clients whose data can be erased").And.Contain($"/super/clients/{due}").And.NotContain($"/super/clients/{recent}");
        (await browser.GetPageAsync($"/super/clients/{due}")).Should().Contain("Its data is kept for 90 days").And.Contain("Erase data");
        (await browser.GetPageAsync($"/super/clients/{recent}")).Should().Contain("Its data is kept for 90 days").And.NotContain("Erase data");

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var erased = await scope.ServiceProvider.GetRequiredService<ClientErasureHandler>().EraseAsync(due, "Old Spa", _cancellationToken);
            erased.Succeeded.Should().BeTrue(erased.Error);
        }

        var page = await browser.GetPageAsync($"/super/clients/{due}");
        page.Should().Contain("data was erased on").And.NotContain("Reactivate").And.NotContain("Invite the owner");
        (await browser.GetPageAsync("/super")).Should().NotContain($"/super/clients/{due}");
    }

    private async Task<Guid> CancelledClientAsync(string name, DateTimeOffset cancelled)
    {
        var client = await TestClients.CreateAsync(app, name, verified: true, _cancellationToken);
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        await context.Database.ExecuteSqlAsync($"UPDATE clients SET status = 'Cancelled', cancelled_utc = {cancelled} WHERE id = {client.Client.Id}", _cancellationToken);
        return client.Client.Id;
    }
}
