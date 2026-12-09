using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.SuperAdmin;

/// <summary>
/// The super-admin's client pages over HTTP (their first, server-rendered view) and the invite they send.
/// The interactive buttons call the handlers, which have their own tests.
/// </summary>
public sealed class SuperAdminClientPagesTests(WebAppFactory app)
{
    private const string NewPassword = "a brand new long password";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_super_admin_sees_the_client_list_and_a_clients_details()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);

        (await browser.GetPageAsync("/super/clients")).Should().Contain("Bella Salon").And.Contain(client.Hostname);

        var details = await browser.GetPageAsync($"/super/clients/{client.Client.Id}");
        details.Should().Contain("Bella Salon").And.Contain(client.Hostname).And.Contain("Main").And.Contain("Invite the owner");
        details.Should().Contain("Back to clients").And.Contain("Cancel</span>");
        details.Should().Contain("Staff limit").And.Contain("Active staff now: 0.");
        details.Should().Contain("Modules").And.Contain("Space for post pictures").And.Contain("Used now: 0.0 MB. Leave empty for the default, 200 MB.");

        (await browser.GetPageAsync("/super/clients/new")).Should().Contain("Add client");
    }

    [Fact]
    public async Task An_unknown_client_shows_a_message()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);

        (await browser.GetPageAsync($"/super/clients/{Guid.NewGuid()}")).Should().Contain("This client does not exist.");
    }

    [Theory]
    [InlineData("/super/clients")]
    [InlineData("/super/clients/new")]
    public async Task Owners_cannot_open_the_client_pages(string path)
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.RedirectOfAsync(path)).Should().StartWith("/account/access-denied");
    }

    [Fact]
    public async Task A_new_client_appears_in_the_list()
    {
        var slug = $"n{Guid.NewGuid():N}"[..16];
        var created = await CreateClientAsync(slug, ownerEmail: null);
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);

        (await browser.GetPageAsync("/super/clients")).Should().Contain($"{slug}.localhost");
        (await browser.GetPageAsync($"/super/clients/{created}")).Should().Contain("Quezon City");
    }

    [Fact]
    public async Task An_invited_owner_sets_a_password_and_signs_in_to_their_new_client()
    {
        var slug = $"n{Guid.NewGuid():N}"[..16];
        var email = $"owner{Guid.NewGuid():N}@example.com";
        await CreateClientAsync(slug, email);
        using var browser = new AdminBrowser(app);

        var link = app.Emails.LastLinkTo(email);
        link.Should().StartWith("/account/accept-invite?userId=");
        (await browser.GetPageAsync(link)).Should().Contain("Welcome! Set your password");

        var next = await browser.SubmitForRedirectAsync(link, "set-password", new Dictionary<string, string>
        {
            ["Input.Password"] = NewPassword,
            ["Input.ConfirmPassword"] = NewPassword,
        });
        next.Should().Be("/admin/login?Notice=password-set");

        var setup = await browser.SubmitForRedirectAsync("/admin/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = email,
            ["Input.Password"] = NewPassword,
        });
        setup.Should().Be("/account/setup-authenticator");
    }

    [Fact]
    public async Task An_invite_link_works_once_and_is_not_a_password_reset_link()
    {
        var email = $"owner{Guid.NewGuid():N}@example.com";
        await CreateClientAsync($"n{Guid.NewGuid():N}"[..16], email);
        using var browser = new AdminBrowser(app);
        var link = app.Emails.LastLinkTo(email);
        var fields = new Dictionary<string, string> { ["Input.Password"] = NewPassword, ["Input.ConfirmPassword"] = NewPassword };

        var asReset = link.Replace("/account/accept-invite", "/account/set-password", StringComparison.Ordinal);
        (await browser.SubmitForPageAsync(asReset, "set-password", fields)).Should().Contain("This link is not valid or has expired.");

        await browser.SubmitForRedirectAsync(link, "set-password", fields);
        (await browser.SubmitForPageAsync(link, "set-password", fields)).Should().Contain("This link is not valid or has expired.");
    }

    private async Task<Guid> CreateClientAsync(string slug, string? ownerEmail)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateClientHandler>();
        var result = await handler.HandleAsync(
            new CreateClientRequest("New Clinic", slug, "Asia/Manila", "PHP", 2, "Quezon City", ownerEmail is null ? null : "Ana Cruz", ownerEmail),
            _cancellationToken);
        result.Succeeded.Should().BeTrue(result.Error);
        result.Value!.Warning.Should().BeNull();
        return result.Value.ClientId;
    }
}
