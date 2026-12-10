using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>
/// The client sites' cached answers. A post saved straight through the store, without an admin action, shows which
/// answers come from the cache.
/// </summary>
public sealed class SiteOutputCacheTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_sitemap_is_cached_per_client_until_an_admin_change_for_that_client()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var other = await TestSites.CreateAsync(app, "Other Salon", _cancellationToken);
        await TestPosts.SwitchAsync(app, site.Test.Client.Id, on: true, _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        using var otherBrowser = new AdminBrowser(app, other.Hostname);
        (await browser.GetPageAsync("/sitemap.xml")).Should().Contain(site.Hostname);
        (await otherBrowser.GetPageAsync("/sitemap.xml")).Should().Contain(other.Hostname, "each client has its own entry");

        await TestPosts.AddAsync(app, site.Test.Client.Id, "Holiday hours", "We are open.", published: true, _cancellationToken);
        (await browser.GetPageAsync("/sitemap.xml")).Should().NotContain("holiday-hours", "the sitemap comes from the cache");

        await RecordAdminChangeAsync(other.Test.Client.Id);
        (await browser.GetPageAsync("/sitemap.xml")).Should().NotContain("holiday-hours", "another client's change leaves this one cached");

        await RecordAdminChangeAsync(site.Test.Client.Id);
        (await browser.GetPageAsync("/sitemap.xml")).Should().Contain("/posts/holiday-hours");
    }

    [Fact]
    public async Task Pages_are_never_cached_because_each_carries_the_visitors_own_form_token()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await TestPosts.SwitchAsync(app, site.Test.Client.Id, on: true, _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        (await browser.GetPageAsync("/posts")).Should().Contain("There are no posts yet");

        await TestPosts.AddAsync(app, site.Test.Client.Id, "Holiday hours", "We are open.", published: true, _cancellationToken);

        (await browser.GetPageAsync("/posts")).Should().Contain("Holiday hours");
    }

    private async Task RecordAdminChangeAsync(Guid clientId)
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: false, _cancellationToken);
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().RecordAsync(
            clientId, "test.change", "A test change.", null, _cancellationToken, new CurrentAdminInfo(superAdmin.Id, "Test", AccountKind.SuperAdmin));
    }
}
