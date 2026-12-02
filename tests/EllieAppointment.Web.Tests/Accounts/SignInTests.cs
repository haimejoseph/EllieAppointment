using System.Net;
using EllieAppointment.Application.Accounts;

namespace EllieAppointment.Web.Tests.Accounts;

/// <summary>Signing in to the admin areas through the real pages, over HTTP.</summary>
public sealed class SignInTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_owner_signs_in_with_password_and_authenticator_code_and_sees_their_client()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var next = await browser.SubmitForRedirectAsync("/admin/login", "login", Credentials(owner));
        next.Should().Be("/account/two-factor?ReturnUrl=%2Fadmin");

        var home = await browser.SubmitForRedirectAsync(next, "two-factor", new Dictionary<string, string> { ["Input.Code"] = Totp.Code(owner.AuthenticatorKey!) });
        home.Should().Be("/admin");

        var page = await browser.GetPageAsync("/admin");
        page.Should().Contain("Bella Salon").And.Contain("Welcome, Ana Cruz");
    }

    [Fact]
    public async Task The_password_alone_is_not_enough()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        await browser.SubmitForRedirectAsync("/admin/login", "login", Credentials(owner));

        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/admin/login");
    }

    [Fact]
    public async Task A_wrong_authenticator_code_is_refused()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        var next = await browser.SubmitForRedirectAsync("/admin/login", "login", Credentials(owner));

        var page = await browser.SubmitForPageAsync(next, "two-factor", new Dictionary<string, string> { ["Input.Code"] = WrongCode(owner) });

        page.Should().Contain("That code is not correct");
        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/admin/login");
    }

    [Fact]
    public async Task A_recovery_code_works_once_instead_of_the_authenticator()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        var recoveryCode = await TestAccounts.NewRecoveryCodeAsync(app, owner.Id);
        using var browser = new AdminBrowser(app);
        await browser.SubmitForRedirectAsync("/admin/login", "login", Credentials(owner));

        var home = await browser.SubmitForRedirectAsync("/account/recovery-code?ReturnUrl=%2Fadmin", "recovery-code", new Dictionary<string, string> { ["Input.Code"] = recoveryCode });

        home.Should().Be("/admin");
        (await browser.GetPageAsync("/admin")).Should().Contain("Bella Salon");

        using var secondBrowser = new AdminBrowser(app);
        await secondBrowser.SubmitForRedirectAsync("/admin/login", "login", Credentials(owner));
        var page = await secondBrowser.SubmitForPageAsync("/account/recovery-code", "recovery-code", new Dictionary<string, string> { ["Input.Code"] = recoveryCode });
        page.Should().Contain("not correct or was already used");
    }

    [Fact]
    public async Task A_wrong_password_shows_one_message_for_unknown_and_known_accounts()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var wrongPassword = await browser.SubmitForPageAsync("/admin/login", "login", Credentials(owner, password: "not the password"));
        var unknownEmail = await browser.SubmitForPageAsync("/admin/login", "login", Credentials(owner, email: "nobody@example.com"));

        wrongPassword.Should().Contain("The email or password is not correct.");
        unknownEmail.Should().Contain("The email or password is not correct.");
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await browser.SubmitForPageAsync("/admin/login", "login", Credentials(owner, password: "not the password"));
        }

        var page = await browser.SubmitForPageAsync("/admin/login", "login", Credentials(owner));
        page.Should().Contain("Too many attempts");
    }

    [Fact]
    public async Task Each_area_signs_in_only_its_own_accounts()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        (await browser.SubmitForPageAsync("/super/login", "login", Credentials(owner))).Should().Contain("The email or password is not correct.");
        (await browser.SubmitForPageAsync("/admin/login", "login", Credentials(superAdmin))).Should().Contain("The email or password is not correct.");
    }

    [Fact]
    public async Task The_super_admin_signs_in_at_their_own_page()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        await browser.SignInAsync(superAdmin);

        (await browser.GetPageAsync("/super")).Should().Contain("Super-admin").And.Contain("Welcome, Ana Cruz");
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.SignOutAsync("/admin")).Should().Be("/admin/login");

        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/admin/login");
    }

    [Theory]
    [InlineData("https://evil.example.com/admin")]
    [InlineData("//evil.example.com/admin")]
    [InlineData("/\\evil.example.com")]
    [InlineData("/super")]
    public async Task Sign_in_never_returns_to_another_site_or_area(string returnUrl)
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var next = await browser.SubmitForRedirectAsync($"/admin/login?ReturnUrl={Uri.EscapeDataString(returnUrl)}", "login", Credentials(owner));

        next.Should().Be("/account/two-factor?ReturnUrl=%2Fadmin");
    }

    [Fact]
    public async Task Sign_in_returns_to_the_page_that_asked_for_it()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var next = await browser.SubmitForRedirectAsync("/admin/login?ReturnUrl=%2Fadmin%2Fsettings%3Ftab%3D2", "login", Credentials(owner));

        next.Should().Be("/account/two-factor?ReturnUrl=%2Fadmin%2Fsettings%3Ftab%3D2");
    }

    [Fact]
    public async Task A_form_post_without_the_anti_forgery_token_is_refused()
    {
        using var browser = new AdminBrowser(app);
        using var client = app.CreateClientFor("admin.localhost");
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "login",
            ["Input.Email"] = "ana@example.com",
            ["Input.Password"] = "whatever password",
        });

        using var response = await client.PostAsync("/admin/login", content, _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static Dictionary<string, string> Credentials(TestAccount account, string? email = null, string? password = null) => new()
    {
        ["Input.Email"] = email ?? account.Email,
        ["Input.Password"] = password ?? account.Password,
    };

    private static string WrongCode(TestAccount account)
    {
        var right = Totp.Code(account.AuthenticatorKey!);
        return right == "000000" ? "111111" : "000000";
    }
}
