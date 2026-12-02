using System.Net;
using EllieAppointment.Api;

namespace EllieAppointment.Web.Tests.Clients;

/// <summary>
/// The whole app, through HTTP: the request host decides which client's pages are shown.
/// </summary>
public sealed class ClientSiteTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_client_hostname_shows_that_clients_own_name()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var dental = await TestClients.CreateAsync(app, "Bright Dental", verified: true, _cancellationToken);

        var bellaPage = await GetPageAsync(bella.Hostname);
        var dentalPage = await GetPageAsync(dental.Hostname);

        bellaPage.Should().Contain("<h1>Bella Salon</h1>").And.NotContain("Bright Dental");
        dentalPage.Should().Contain("<h1>Bright Dental</h1>").And.NotContain("Bella Salon");
    }

    [Fact]
    public async Task A_hostname_is_matched_whatever_its_letter_case()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);

        var page = await GetPageAsync(bella.Hostname.ToUpperInvariant());

        page.Should().Contain("<h1>Bella Salon</h1>");
    }

    [Theory]
    [InlineData("nobody.localhost")]
    [InlineData("evil.example.com")]
    public async Task An_unknown_host_gets_the_not_found_page(string host)
    {
        using var client = app.CreateClientFor(host);

        var response = await client.GetAsync("/", _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("<h1>Not found</h1>");
    }

    [Fact]
    public async Task An_unverified_hostname_is_not_served()
    {
        var pending = await TestClients.CreateAsync(app, "Pending Spa", verified: false, _cancellationToken);
        using var client = app.CreateClientFor(pending.Hostname);

        var response = await client.GetAsync("/", _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(_cancellationToken)).Should().NotContain("Pending Spa");
    }

    [Fact]
    public async Task The_admin_address_shows_the_sign_in_page()
    {
        using var client = app.CreateClientFor("admin.localhost");

        var response = await client.GetAsync("/", _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.RequestMessage!.RequestUri!.AbsolutePath.Should().Be("/admin/login");
        (await response.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("<h1>Sign in</h1>");
    }

    [Fact]
    public async Task Health_answers_on_any_host()
    {
        using var client = app.CreateClientFor("10.0.0.5");

        var response = await client.GetAsync(EllieApi.HealthPath, _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<string> GetPageAsync(string host)
    {
        using var client = app.CreateClientFor(host);
        var response = await client.GetAsync("/", _cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(_cancellationToken);
    }
}
