using System.Net;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Posts;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>The public posts pages, post pictures, and the sitemap, over HTTP.</summary>
public sealed class PostPagesTests(WebAppFactory app)
{
    private static readonly byte[] _jpeg = [0xFF, 0xD8, 0xFF, 0xDB, 1, 2, 3];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_published_post_appears_on_the_home_page_the_posts_page_and_its_own_page()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await SwitchPostsAsync(site.Test.Client.Id, on: true);
        var post = await AddPostAsync(site.Test.Client.Id, "Holiday promo", "## Half price\n**All** cuts until [Sunday](https://bella.example/promo).", published: true, withPicture: true);
        using var browser = new AdminBrowser(app, site.Hostname);

        var home = WebUtility.HtmlDecode(await browser.GetPageAsync("/"));
        home.Should().Contain("Latest posts").And.Contain("Holiday promo").And.Contain("href=\"/posts/holiday-promo\"").And.Contain("href=\"/posts\"");

        (await browser.GetPageAsync("/posts")).Should().Contain("Holiday promo").And.Contain($"/media/posts/{post.Images[0].Id}/thumb");

        var page = await browser.GetPageAsync("/posts/holiday-promo");
        page.Should().Contain("<h1>Holiday promo</h1>")
            .And.Contain("<h2>Half price</h2>")
            .And.Contain("<strong>All</strong>")
            .And.Contain("<a href=\"https://bella.example/promo\" rel=\"nofollow noopener noreferrer\">Sunday</a>")
            .And.Contain("<meta name=\"description\" content=\"Half price All cuts until Sunday.\"")
            .And.Contain($"<meta property=\"og:image\" content=\"http://{site.Hostname}/media/posts/{post.Images[0].Id}/web\"")
            .And.Contain($"<link rel=\"canonical\" href=\"http://{site.Hostname}/posts/holiday-promo\"");

        using var picture = await browser.GetAsync($"/media/posts/{post.Images[0].Id}/web");
        picture.StatusCode.Should().Be(HttpStatusCode.OK);
        picture.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        picture.Headers.CacheControl!.Public.Should().BeTrue();
    }

    [Fact]
    public async Task Typed_html_and_script_links_show_as_text()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await SwitchPostsAsync(site.Test.Client.Id, on: true);
        await AddPostAsync(site.Test.Client.Id, "Hello <b>there</b>", "<script>alert('x')</script>\n[click](javascript:alert(1))\n<img src=x onerror=alert(1)>", published: true);
        using var browser = new AdminBrowser(app, site.Hostname);

        var page = await browser.GetPageAsync(SitePath("hello-b-there-b"));

        page.Should().Contain("&lt;script&gt;alert(&#x27;x&#x27;)&lt;/script&gt;")
            .And.Contain("&lt;img src=x onerror=alert(1)&gt;")
            .And.Contain("Hello &lt;b&gt;there&lt;/b&gt;")
            .And.NotContain("<script>alert")
            .And.NotContain("href=\"javascript:");
    }

    [Fact]
    public async Task Drafts_and_their_pictures_never_appear_on_the_site()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await SwitchPostsAsync(site.Test.Client.Id, on: true);
        var draft = await AddPostAsync(site.Test.Client.Id, "Secret plans", "Not yet.", published: false, withPicture: true);
        using var browser = new AdminBrowser(app, site.Hostname);

        (await browser.GetPageAsync("/")).Should().NotContain("Secret plans").And.NotContain("Latest posts").And.NotContain("href=\"/posts\"");
        (await browser.GetPageAsync("/posts")).Should().Contain("There are no posts yet").And.NotContain("Secret plans");
        (await browser.GetAsync("/posts/secret-plans")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync($"/media/posts/{draft.Images[0].Id}/web")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync($"/media/posts/{draft.Images[0].Id}/thumb")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task With_the_module_off_every_post_address_is_not_found()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var post = await AddPostAsync(site.Test.Client.Id, "Holiday promo", "Hi", published: true, withPicture: true);
        using var browser = new AdminBrowser(app, site.Hostname);

        (await browser.GetAsync("/posts")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync("/posts/holiday-promo")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync($"/media/posts/{post.Images[0].Id}/web")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetPageAsync("/")).Should().NotContain("Latest posts");
        (await browser.GetPageAsync("/sitemap.xml")).Should().NotContain("/posts");
    }

    [Fact]
    public async Task Another_clients_posts_and_pictures_are_not_found()
    {
        var bella = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var other = await TestSites.CreateAsync(app, "Other Spa", _cancellationToken);
        await SwitchPostsAsync(bella.Test.Client.Id, on: true);
        await SwitchPostsAsync(other.Test.Client.Id, on: true);
        var post = await AddPostAsync(bella.Test.Client.Id, "Bella only", "Hi", published: true, withPicture: true);
        using var browser = new AdminBrowser(app, other.Hostname);

        (await browser.GetAsync("/posts/bella-only")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync($"/media/posts/{post.Images[0].Id}/web")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetPageAsync("/posts")).Should().NotContain("Bella only");
    }

    [Fact]
    public async Task Posts_come_in_pages()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await SwitchPostsAsync(site.Test.Client.Id, on: true);
        for (var count = 1; count <= 10; count++)
        {
            await AddPostAsync(site.Test.Client.Id, $"News {count}", "Hi", published: true);
        }

        using var browser = new AdminBrowser(app, site.Hostname);

        (await browser.GetPageAsync("/posts")).Should().Contain("Page 1 of 2").And.Contain("href=\"/posts?page=2\"");
        (await browser.GetPageAsync("/posts?page=2")).Should().Contain("Page 2 of 2").And.Contain("Newer posts");
        (await browser.GetAsync("/posts?page=3")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_sitemap_lists_the_home_page_appointments_and_published_posts()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await SwitchPostsAsync(site.Test.Client.Id, on: true);
        await AddPostAsync(site.Test.Client.Id, "Holiday promo", "Hi", published: true);
        await AddPostAsync(site.Test.Client.Id, "Secret plans", "Hi", published: false);
        using var browser = new AdminBrowser(app, site.Hostname);

        var sitemap = await browser.GetPageAsync("/sitemap.xml");
        sitemap.Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>")
            .And.Contain($"<loc>http://{site.Hostname}/</loc>")
            .And.Contain($"<loc>http://{site.Hostname}/appointment</loc>")
            .And.Contain($"<loc>http://{site.Hostname}/posts/holiday-promo</loc>")
            .And.NotContain("secret-plans");
        (await browser.GetPageAsync("/robots.txt")).Should().Contain($"Sitemap: http://{site.Hostname}/sitemap.xml").And.Contain("Disallow: /my-appointment/");
    }

    [Theory]
    [InlineData("/posts")]
    [InlineData("/sitemap.xml")]
    [InlineData("/robots.txt")]
    public async Task Site_addresses_do_not_exist_on_the_admin_address(string path)
    {
        using var browser = new AdminBrowser(app);

        (await browser.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static string SitePath(string slug) => $"/posts/{slug}";

    private async Task SwitchPostsAsync(Guid clientId, bool on)
    {
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        var client = await context.Clients.SingleAsync(candidate => candidate.Id == clientId, _cancellationToken);
        client.SetPostsModule(on, null);
        await context.SaveChangesAsync(_cancellationToken);
    }

    /// <summary>Saves a post through the client's own data access, with one stored picture when asked.</summary>
    private async Task<Post> AddPostAsync(Guid clientId, string title, string body, bool published, bool withPicture = false)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        var store = scope.ServiceProvider.GetRequiredService<IPostStore>();
        var now = DateTimeOffset.UtcNow;
        var post = new Post(title, Post.SlugFor(title, await store.SlugsAsync(_cancellationToken)), body, now);
        if (withPicture)
        {
            var files = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            using var web = new MemoryStream(_jpeg);
            using var thumbnail = new MemoryStream(_jpeg);
            post.AddImage(
                await files.SaveAsync(clientId, "posts", ".jpg", web, _cancellationToken),
                await files.SaveAsync(clientId, "posts", ".jpg", thumbnail, _cancellationToken),
                _jpeg.Length * 2,
                10,
                now);
        }

        if (published)
        {
            post.Publish(now);
        }

        (await store.AddAsync(post, _cancellationToken)).Succeeded.Should().BeTrue();
        return post;
    }
}
