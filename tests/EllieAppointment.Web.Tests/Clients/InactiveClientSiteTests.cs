using System.Net;
using EllieAppointment.Api;
using EllieAppointment.Web.Tests.Accounts;

namespace EllieAppointment.Web.Tests.Clients;

/// <summary>A suspended or cancelled client's public site says it is unavailable; nothing is deleted.</summary>
public sealed class InactiveClientSiteTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Suspended", "/")]
    [InlineData("Cancelled", "/")]
    [InlineData("Suspended", "/any/page?token=abc")]
    public async Task Every_page_shows_temporarily_unavailable(string status, string path)
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, status, _cancellationToken);
        using var http = app.CreateClientFor(client.Hostname);

        using var response = await http.GetAsync(path, _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var page = await response.Content.ReadAsStringAsync(_cancellationToken);
        page.Should().Contain("This site is temporarily unavailable").And.NotContain("Bella Salon");
    }

    [Fact]
    public async Task Health_still_answers_on_an_inactive_clients_address()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, "Suspended", _cancellationToken);
        using var http = app.CreateClientFor(client.Hostname);

        using var response = await http.GetAsync(EllieApi.HealthPath, _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_reactivated_clients_site_is_back()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, "Suspended", _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, "Active", _cancellationToken);
        using var http = app.CreateClientFor(client.Hostname);

        using var response = await http.GetAsync("/", _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("Bella Salon");
    }
}
