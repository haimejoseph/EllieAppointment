using System.Net;

namespace EllieAppointment.Web.Tests;

public sealed class HomePageTests(WebAppFactory app)
{
    [Fact]
    public async Task Home_page_renders_on_the_server()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = app.CreateClient();

        var response = await client.GetAsync("/", cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/html");
        (await response.Content.ReadAsStringAsync(cancellationToken)).Should().Contain("<h1>EllieAppointment</h1>");
    }
}
