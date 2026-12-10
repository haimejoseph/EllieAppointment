using System.Net;
using System.Text.Json;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Appointments;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Site;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>The download of a customer's data over HTTP. Erasing is a button in an interactive dialog, tested on its handler.</summary>
public sealed class CustomerDataPagesTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_downloads_a_customers_data_as_a_file_no_browser_keeps()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var appointmentId = await TestSites.BookAsync(app, site, site.AnaId, DateTimeOffset.UtcNow.AddDays(2), "Juan dela Cruz", _cancellationToken);
        var customerId = await CustomerOfAsync(appointmentId);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        using var response = await browser.GetAsync(CustomerDataDownload.Href(customerId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Content.Headers.ContentDisposition!.FileName.Should().StartWith("customer-data-");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_cancellationToken));
        json.RootElement.GetProperty("business").GetString().Should().Be("Bella Salon");
        json.RootElement.GetProperty("customer").GetProperty("name").GetString().Should().Be("Juan dela Cruz");
        json.RootElement.GetProperty("appointments").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task A_branch_manager_and_another_business_cannot_download_it()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var appointmentId = await TestSites.BookAsync(app, site, site.AnaId, DateTimeOffset.UtcNow.AddDays(2), "Juan dela Cruz", _cancellationToken);
        var customerId = await CustomerOfAsync(appointmentId);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        var otherOwner = await TestAccounts.CreateAsync(app, AccountKind.Owner, other.Client.Id, withAuthenticator: true, _cancellationToken);

        using (var managerBrowser = new AdminBrowser(app))
        {
            await managerBrowser.SignInAsync(manager);
            (await managerBrowser.RedirectOfAsync(CustomerDataDownload.Href(customerId))).Should().StartWith("/account/access-denied");
        }

        using var otherBrowser = new AdminBrowser(app);
        await otherBrowser.SignInAsync(otherOwner);
        using var response = await otherBrowser.GetAsync(CustomerDataDownload.Href(customerId));
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<Guid> CustomerOfAsync(Guid appointmentId)
    {
        await using var system = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        return (await system.Appointments.SingleAsync(appointment => appointment.Id == appointmentId, _cancellationToken)).CustomerId!.Value;
    }
}
