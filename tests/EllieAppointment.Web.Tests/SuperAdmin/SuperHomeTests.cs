using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Tests.Accounts;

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
}
