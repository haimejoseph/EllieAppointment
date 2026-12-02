using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Accounts;

/// <summary>Who reaches which admin area, and when a session ends.</summary>
public sealed class AdminAccessTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/admin", "/admin/login?ReturnUrl=%2Fadmin")]
    [InlineData("/super", "/super/login?ReturnUrl=%2Fsuper")]
    [InlineData("/account/setup-authenticator", "/admin/login?ReturnUrl=%2Faccount%2Fsetup-authenticator")]
    public async Task Signed_out_visitors_go_to_the_areas_sign_in_page(string path, string expectedRedirect)
    {
        using var browser = new AdminBrowser(app);

        (await browser.RedirectOfAsync(path)).Should().Be(expectedRedirect);
    }

    [Fact]
    public async Task The_admin_address_root_goes_to_the_client_admin_area()
    {
        using var browser = new AdminBrowser(app);

        (await browser.RedirectOfAsync("/")).Should().Be("/admin");
    }

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/login")]
    [InlineData("/super/login")]
    [InlineData("/account/forgot-password")]
    public async Task Admin_pages_do_not_exist_on_a_clients_site(string path)
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        using var browser = new AdminBrowser(app, client.Hostname);

        using var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_owner_cannot_open_the_super_admin_area()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.RedirectOfAsync("/super")).Should().StartWith("/account/access-denied");
        (await browser.GetPageAsync("/account/access-denied")).Should().Contain("No access").And.Contain("href=\"/admin\"");
    }

    [Fact]
    public async Task The_super_admin_cannot_open_a_client_admin_area()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);

        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/account/access-denied");
    }

    [Fact]
    public async Task Each_owner_sees_only_their_own_client()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var dental = await TestClients.CreateAsync(app, "Bright Dental", verified: true, _cancellationToken);
        var bellaOwner = await TestAccounts.CreateAsync(app, AccountKind.Owner, bella.Client.Id, withAuthenticator: true, _cancellationToken);
        var dentalOwner = await TestAccounts.CreateAsync(app, AccountKind.Owner, dental.Client.Id, withAuthenticator: true, _cancellationToken);
        using var bellaBrowser = new AdminBrowser(app);
        using var dentalBrowser = new AdminBrowser(app);

        await bellaBrowser.SignInAsync(bellaOwner);
        await dentalBrowser.SignInAsync(dentalOwner);

        (await bellaBrowser.GetPageAsync("/admin")).Should().Contain("Bella Salon").And.NotContain("Bright Dental");
        (await dentalBrowser.GetPageAsync("/admin")).Should().Contain("Bright Dental").And.NotContain("Bella Salon");
    }

    [Fact]
    public async Task Without_an_authenticator_the_only_way_in_is_setting_one_up()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: false, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var next = await browser.SubmitForRedirectAsync("/admin/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = owner.Email,
            ["Input.Password"] = owner.Password,
        });

        next.Should().Be("/account/setup-authenticator");
        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/account/access-denied");
        (await browser.RedirectOfAsync("/account/access-denied")).Should().Be("/account/setup-authenticator");
    }

    [Fact]
    public async Task Setting_up_the_authenticator_shows_recovery_codes_and_opens_the_admin_area()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: false, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SubmitForRedirectAsync("/admin/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = owner.Email,
            ["Input.Password"] = owner.Password,
        });

        var setupPage = await browser.GetPageAsync("/account/setup-authenticator");
        setupPage.Should().Contain("data:image/png;base64,");
        var key = await AuthenticatorKeyAsync(owner.Id);

        var codesPage = await browser.SubmitForPageAsync("/account/setup-authenticator", "setup-authenticator", new Dictionary<string, string>
        {
            ["Input.Code"] = Totp.Code(key),
        });

        codesPage.Should().Contain("Save your recovery codes");
        (await browser.GetPageAsync("/admin")).Should().Contain("Bella Salon");
    }

    [Fact]
    public async Task A_wrong_code_does_not_turn_on_the_authenticator()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: false, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SubmitForRedirectAsync("/admin/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = owner.Email,
            ["Input.Password"] = owner.Password,
        });

        var page = await browser.SubmitForPageAsync("/account/setup-authenticator", "setup-authenticator", new Dictionary<string, string>
        {
            ["Input.Code"] = "12345",
        });

        page.Should().NotContain("Save your recovery codes");
        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/account/access-denied");
    }

    [Theory]
    [InlineData("Suspended")]
    [InlineData("Cancelled")]
    public async Task Owners_of_an_inactive_client_cannot_sign_in(string status)
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, status, _cancellationToken);
        using var browser = new AdminBrowser(app);

        var rightPassword = await browser.SubmitForPageAsync("/admin/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = owner.Email,
            ["Input.Password"] = owner.Password,
        });
        var wrongPassword = await browser.SubmitForPageAsync("/admin/login", "login", new Dictionary<string, string>
        {
            ["Input.Email"] = owner.Email,
            ["Input.Password"] = "not the password",
        });

        rightPassword.Should().Contain("not active right now");
        wrongPassword.Should().Contain("The email or password is not correct.").And.NotContain("not active");
    }

    [Fact]
    public async Task A_reactivated_client_can_sign_in_again()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, "Suspended", _cancellationToken);
        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, "Active", _cancellationToken);
        using var browser = new AdminBrowser(app);

        await browser.SignInAsync(owner);

        (await browser.GetPageAsync("/admin")).Should().Contain("Bella Salon");
    }

    [Fact]
    public async Task Suspending_a_client_ends_its_open_sessions()
    {
        // Session checks run on every request here instead of every minute.
        using var checkingEveryRequest = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero)));
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(checkingEveryRequest);
        await browser.SignInAsync(owner);
        (await browser.GetPageAsync("/admin")).Should().Contain("Bella Salon");

        await TestAccounts.SetClientStatusAsync(app, client.Client.Id, "Suspended", _cancellationToken);

        (await browser.RedirectOfAsync("/admin")).Should().StartWith("/admin/login");
    }

    [Fact]
    public async Task Sign_in_attempts_are_rate_limited_per_address()
    {
        using var limited = app.WithConfiguration(Web.Accounts.AccountsServiceCollectionExtensions.SignInRateLimitKey, "2");
        using var browser = new AdminBrowser(limited);
        var fields = new Dictionary<string, string> { ["Input.Email"] = "nobody@example.com", ["Input.Password"] = "whatever password" };

        (await browser.SubmitAsync("/admin/login", "login", fields)).Dispose();
        (await browser.SubmitAsync("/admin/login", "login", fields)).Dispose();
        using var third = await browser.SubmitAsync("/admin/login", "login", fields);

        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private async Task<string> AuthenticatorKeyAsync(Guid userId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return (await userManager.GetAuthenticatorKeyAsync((await userManager.FindByIdAsync(userId.ToString()))!))!;
    }
}
