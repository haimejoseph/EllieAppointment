using System.Net;
using EllieAppointment.Web.Components.Pages;
using Microsoft.AspNetCore.Mvc.Testing;

namespace EllieAppointment.Web.Tests;

public sealed class HomePageTests(WebAppFactory app)
{
    [Fact]
    public async Task Home_page_renders_on_the_server()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = app.WithConfiguration(Home.ProductPageRedirectKey, "");
        using var client = host.CreateClient();

        var response = await client.GetAsync("/", cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/html");
        (await response.Content.ReadAsStringAsync(cancellationToken)).Should().Contain("<h1>EllieAppointment</h1>");
    }

    [Fact]
    public async Task In_development_the_product_page_leads_to_the_super_admin_area()
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location.Should().Be(new Uri("http://admin.localhost:5000/super"));
    }

    [Fact]
    public async Task A_clients_home_page_is_not_redirected()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var salon = await TestClients.CreateAsync(app, "Bella Salon", verified: true, cancellationToken);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri($"http://{salon.Hostname}"),
        });

        (await client.GetStringAsync("/", cancellationToken)).Should().Contain("Bella Salon");
    }
}
