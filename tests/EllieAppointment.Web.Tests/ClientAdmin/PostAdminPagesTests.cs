using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Posts;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Site;

namespace EllieAppointment.Web.Tests.ClientAdmin;

/// <summary>
/// The owner's posts pages over HTTP (their first, server-rendered view), the preview, and draft pictures on the
/// admin address. The editor's buttons call <see cref="PostsHandler"/>, which has its own tests.
/// </summary>
public sealed class PostAdminPagesTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_lists_edits_and_previews_a_draft_with_its_picture()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        await TestPosts.SwitchAsync(app, client.Client.Id, on: true, _cancellationToken);
        var post = await TestPosts.AddAsync(app, client.Client.Id, "Rainy day offer", "**Free** tea with every haircut.", published: false, _cancellationToken, withPicture: true);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("href=\"/admin/posts\"");
        (await browser.GetPageAsync("/admin/posts")).Should().Contain("New post").And.Contain("Rainy day offer").And.Contain("Draft").And.Contain("Picture space used: 0.0 of 200 MB");
        var editor = WebUtility.HtmlDecode(await browser.GetPageAsync($"/admin/posts/{post.Id}"));
        editor.Should().Contain("Rainy day offer").And.Contain("Pictures (1 of 10)").And.Contain("/posts/rainy-day-offer").And.Contain($"/admin/posts/{post.Id}/preview");
        (await browser.GetPageAsync("/admin/posts/new")).Should().Contain("Save draft");

        var preview = await browser.GetPageAsync($"/admin/posts/{post.Id}/preview");

        preview.Should().Contain("<h1>Rainy day offer</h1>").And.Contain("<strong>Free</strong>").And.Contain("Draft: not on your site yet")
            .And.Contain("href=\"/admin/posts/look/theme.css?v=").And.Contain($"/media/posts/{post.Images[0].Id}/web");
        using var stylesheet = await browser.GetAsync("/admin/posts/look/theme.css");
        stylesheet.StatusCode.Should().Be(HttpStatusCode.OK);
        (await stylesheet.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("--site-color-primary");
        using var picture = await browser.GetAsync($"/media/posts/{post.Images[0].Id}/thumb");
        picture.StatusCode.Should().Be(HttpStatusCode.OK, "the owner sees their own drafts' pictures on the admin address");
    }

    [Fact]
    public async Task While_the_module_is_off_the_owner_is_told_and_nothing_is_shown()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var post = await TestPosts.AddAsync(app, client.Client.Id, "Kept post", "Text.", published: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().NotContain("href=\"/admin/posts\"");
        WebUtility.HtmlDecode(await browser.GetPageAsync("/admin/posts")).Should().Contain(PostsHandler.ModuleOff).And.NotContain("Kept post");
        WebUtility.HtmlDecode(await browser.GetPageAsync($"/admin/posts/{post.Id}")).Should().Contain(PostsHandler.ModuleOff).And.NotContain("Kept post");
        (await browser.GetAsync($"/admin/posts/{post.Id}/preview")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_branch_manager_has_no_posts_pages()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        await TestPosts.SwitchAsync(app, client.Client.Id, on: true, _cancellationToken);
        var post = await TestPosts.AddAsync(app, client.Client.Id, "Owner only", "Text.", published: false, _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(manager);

        (await browser.GetPageAsync("/admin")).Should().NotContain("href=\"/admin/posts\"");
        (await browser.RedirectOfAsync("/admin/posts")).Should().StartWith("/account/access-denied");
        (await browser.RedirectOfAsync($"/admin/posts/{post.Id}/preview")).Should().StartWith("/account/access-denied");
    }

    [Fact]
    public async Task An_owner_cannot_open_another_business_post_or_its_pictures()
    {
        var mine = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        await TestPosts.SwitchAsync(app, mine.Client.Id, on: true, _cancellationToken);
        await TestPosts.SwitchAsync(app, other.Client.Id, on: true, _cancellationToken);
        var secret = await TestPosts.AddAsync(app, other.Client.Id, "Secret plans", "Text.", published: true, _cancellationToken, withPicture: true);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, mine.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin/posts")).Should().NotContain("Secret plans");
        WebUtility.HtmlDecode(await browser.GetPageAsync($"/admin/posts/{secret.Id}")).Should().Contain(PostMessages.NotFound).And.NotContain("Secret plans");
        (await browser.GetAsync($"/admin/posts/{secret.Id}/preview")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync($"/media/posts/{secret.Images[0].Id}/thumb")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
