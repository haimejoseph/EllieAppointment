using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Accounts;

namespace EllieAppointment.Web.Tests.Accounts;

/// <summary>Forgotten passwords, the emailed set-password link, and the first super-admin.</summary>
public sealed class PasswordTests(WebAppFactory app)
{
    private const string NewPassword = "a brand new long password";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_forgotten_password_is_reset_through_the_emailed_link()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var page = await browser.SubmitForPageAsync("/account/forgot-password", "forgot-password", new Dictionary<string, string> { ["Input.Email"] = owner.Email });
        page.Should().Contain("If an account exists for that email");

        var link = app.Emails.LastLinkTo(owner.Email);
        link.Should().StartWith("/account/set-password?userId=");

        var next = await browser.SubmitForRedirectAsync(link, "set-password", new Dictionary<string, string>
        {
            ["Input.Password"] = NewPassword,
            ["Input.ConfirmPassword"] = NewPassword,
        });
        next.Should().Be("/admin/login?Notice=password-set");
        (await browser.GetPageAsync(next)).Should().Contain("Your password is set.");

        await browser.SignInAsync(owner with { Password = NewPassword });
        (await browser.GetPageAsync("/admin")).Should().Contain("Bella Salon");
    }

    [Theory]
    [InlineData("/admin/login", "/account/forgot-password", "/admin/login")]
    [InlineData("/super/login", "/account/forgot-password?ReturnUrl=%2Fsuper%2Flogin", "/super/login")]
    public async Task The_forgot_password_page_leads_back_to_the_sign_in_page_it_was_opened_from(string loginPath, string forgotPath, string backPath)
    {
        using var browser = new AdminBrowser(app);

        (await browser.GetPageAsync(loginPath)).Should().Contain($"href=\"{forgotPath}\"");
        (await browser.GetPageAsync(forgotPath)).Should().Contain($"href=\"{backPath}\"");

        // Still there after the form was sent.
        var fields = new Dictionary<string, string> { ["Input.Email"] = $"nobody{Guid.NewGuid():N}@example.com" };
        (await browser.SubmitForPageAsync(forgotPath, "forgot-password", fields)).Should().Contain($"href=\"{backPath}\"");
    }

    [Theory]
    [InlineData("https%3A%2F%2Fevil.example")]
    [InlineData("%2F%2Fevil.example")]
    [InlineData("not-a-path")]
    public async Task The_forgot_password_page_ignores_other_return_addresses(string returnUrl)
    {
        using var browser = new AdminBrowser(app);

        var page = await browser.GetPageAsync($"/account/forgot-password?ReturnUrl={returnUrl}");

        page.Should().Contain("href=\"/admin/login\"").And.NotContain("href=\"https://evil").And.NotContain("href=\"//evil");
    }

    [Fact]
    public async Task An_unknown_email_gets_the_same_answer_and_no_email()
    {
        using var browser = new AdminBrowser(app);
        var email = $"nobody{Guid.NewGuid():N}@example.com";

        var page = await browser.SubmitForPageAsync("/account/forgot-password", "forgot-password", new Dictionary<string, string> { ["Input.Email"] = email });

        page.Should().Contain("If an account exists for that email");
        app.Emails.To(email).Should().BeEmpty();
    }

    [Fact]
    public async Task A_set_password_link_works_only_once()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SubmitForPageAsync("/account/forgot-password", "forgot-password", new Dictionary<string, string> { ["Input.Email"] = owner.Email });
        var link = app.Emails.LastLinkTo(owner.Email);
        var fields = new Dictionary<string, string> { ["Input.Password"] = NewPassword, ["Input.ConfirmPassword"] = NewPassword };
        await browser.SubmitForRedirectAsync(link, "set-password", fields);

        var page = await browser.SubmitForPageAsync(link, "set-password", fields);

        page.Should().Contain("This link is not valid or has expired.");
    }

    [Theory]
    [InlineData("/account/set-password?userId=00000000-0000-0000-0000-000000000000&code=abc")]
    [InlineData("/account/set-password?code=abc")]
    [InlineData("/account/set-password")]
    public async Task A_broken_link_does_not_set_a_password(string link)
    {
        using var browser = new AdminBrowser(app);

        var page = await browser.SubmitForPageAsync(link, "set-password", new Dictionary<string, string>
        {
            ["Input.Password"] = NewPassword,
            ["Input.ConfirmPassword"] = NewPassword,
        });

        page.Should().Contain("This link is not valid or has expired.");
    }

    [Fact]
    public async Task A_short_password_is_refused()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SubmitForPageAsync("/account/forgot-password", "forgot-password", new Dictionary<string, string> { ["Input.Email"] = owner.Email });

        var page = await browser.SubmitForPageAsync(app.Emails.LastLinkTo(owner.Email), "set-password", new Dictionary<string, string>
        {
            ["Input.Password"] = "short",
            ["Input.ConfirmPassword"] = "short",
        });

        page.Should().Contain("Use at least 12 characters.");
    }

    [Fact]
    public async Task The_create_super_admin_command_prints_a_link_that_sets_the_password()
    {
        var email = $"me{Guid.NewGuid():N}@example.com";
        using var withAdminUrl = app.WithConfiguration(SuperAdminCommand.AdminUrlKey, "http://admin.localhost");
        var output = new StringWriter();

        var exitCode = await SuperAdminCommand.RunAsync(withAdminUrl.Services, [SuperAdminCommand.Name, email, "Joseph", "Reyes"], output);

        exitCode.Should().Be(0, output.ToString());
        var link = output.ToString().Split('\n', StringSplitOptions.TrimEntries).Single(line => line.StartsWith("http", StringComparison.Ordinal));
        using var browser = new AdminBrowser(app);
        var next = await browser.SubmitForRedirectAsync(new Uri(link).PathAndQuery, "set-password", new Dictionary<string, string>
        {
            ["Input.Password"] = NewPassword,
            ["Input.ConfirmPassword"] = NewPassword,
        });
        next.Should().Be("/super/login?Notice=password-set");

        var setup = await browser.SubmitForRedirectAsync("/super/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = email,
            ["Input.Password"] = NewPassword,
        });
        setup.Should().Be("/account/setup-authenticator");
    }

    [Fact]
    public async Task The_command_refuses_an_email_that_is_already_used()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var withAdminUrl = app.WithConfiguration(SuperAdminCommand.AdminUrlKey, "http://admin.localhost");
        var output = new StringWriter();

        var exitCode = await SuperAdminCommand.RunAsync(withAdminUrl.Services, [SuperAdminCommand.Name, superAdmin.Email], output);

        exitCode.Should().Be(1);
        output.ToString().Should().Contain("already taken");
    }
}
