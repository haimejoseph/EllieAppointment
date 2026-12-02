using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.SuperAdmin;

public sealed class AuditPagesTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_sign_in_is_recorded_with_the_person_and_their_client()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        await browser.SignInAsync(owner);

        var entries = await EntriesAsync(client.Client.Id);
        entries.Should().ContainSingle(entry => entry.Action == AuditActions.SignedIn)
            .Which.Should().Match<AuditEntryInfo>(entry => entry.ActorName == "Ana Cruz" && entry.Summary == "Signed in with the authenticator.");
    }

    [Fact]
    public async Task The_super_admin_reads_the_audit_log_and_owners_cannot()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var ownerBrowser = new AdminBrowser(app);
        using var superBrowser = new AdminBrowser(app);
        await ownerBrowser.SignInAsync(owner);
        await superBrowser.SignInAsync(superAdmin);

        (await superBrowser.GetPageAsync("/super/audit")).Should().Contain("Audit log").And.Contain("Signed in with the authenticator.");
        (await superBrowser.GetPageAsync($"/super/clients/{client.Client.Id}")).Should().Contain("Recent activity");
        (await ownerBrowser.RedirectOfAsync("/super/audit")).Should().StartWith("/account/access-denied");
    }

    private async Task<IReadOnlyList<AuditEntryInfo>> EntriesAsync(Guid clientId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAuditLog>().ListAsync(clientId, 50, _cancellationToken);
    }
}
