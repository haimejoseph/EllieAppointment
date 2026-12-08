using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Branding;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class CreateClientHandlerTests
{
    private readonly FakeClientStore _store = new();
    private readonly FakeAccounts _accounts = new();
    private readonly FakeAuditLog _audit = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creates_the_client_with_its_subdomain_first_branch_and_owner_invite()
    {
        var result = await Handler().HandleAsync(Request() with { OwnerName = "Ana Cruz", OwnerEmail = " ana@example.com " }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        result.Value!.Warning.Should().BeNull();
        var client = _store.Clients.Should().ContainSingle().Subject;
        client.Id.Should().Be(result.Value.ClientId);
        client.Name.Should().Be("Bella Salon");
        client.Slug.Should().Be("bella");
        client.BranchLimit.Should().Be(2);

        var domain = _store.Domains.Should().ContainSingle().Subject;
        domain.Hostname.Should().Be("bella.yourapp.com");
        (domain.IsPrimary, domain.IsVerified, domain.ClientId).Should().Be((true, true, client.Id));

        var branch = _store.Branches.Should().ContainSingle().Subject;
        (branch.Name, branch.Slug, branch.ClientId).Should().Be(("Quezon City", "quezon-city", client.Id));

        var invite = _accounts.Invited.Should().ContainSingle().Subject.Invitation;
        invite.Should().Be(new AccountInvitation(client.Id, AccountKind.Owner, "ana@example.com", "Ana Cruz", "Bella Salon"));

        _audit.Entries.Select(entry => entry.Action).Should().Equal("client.created", "account.invited");
        _audit.Entries.Should().OnlyContain(entry => entry.ClientId == client.Id);
        _audit.Entries[0].Summary.Should().Be("Added client Bella Salon at bella.yourapp.com, with the Fresh design.");

        var theme = _store.Themes.Should().ContainSingle().Subject;
        (theme.ClientId, theme.Design).Should().Be((client.Id, SiteDesign.Fresh));
    }

    [Fact]
    public async Task The_chosen_design_starts_with_its_own_colors()
    {
        var result = await Handler().HandleAsync(Request() with { Design = SiteDesign.Elegant }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var theme = _store.Themes.Should().ContainSingle().Subject;
        theme.Design.Should().Be(SiteDesign.Elegant);
        theme.Colors.Should().Be(ThemeColors.DefaultsFor(SiteDesign.Elegant));
    }

    [Fact]
    public async Task An_unknown_design_is_refused()
    {
        var result = await Handler().HandleAsync(Request() with { Design = (SiteDesign)9 }, _cancellationToken);

        result.Error.Should().Be("Choose one of the three designs.");
        _store.Clients.Should().BeEmpty();
    }

    [Fact]
    public async Task The_owner_can_be_invited_later()
    {
        var result = await Handler().HandleAsync(Request(), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _accounts.Invited.Should().BeEmpty();
    }

    [Fact]
    public async Task The_subdomain_is_lowercased()
    {
        await Handler().HandleAsync(Request() with { Slug = " Bella " }, _cancellationToken);

        _store.Clients.Single().Slug.Should().Be("bella");
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("www")]
    [InlineData("api")]
    [InlineData("super")]
    public async Task Reserved_subdomains_are_refused(string slug)
    {
        var result = await Handler().HandleAsync(Request() with { Slug = slug }, _cancellationToken);

        result.Error.Should().Contain("reserved");
        _store.Clients.Should().BeEmpty();
    }

    [Fact]
    public async Task The_admin_address_is_refused_whatever_it_is_configured_as()
    {
        var handler = Handler(new HostSettings("yourapp.com", "manage.yourapp.com"));

        var result = await handler.HandleAsync(Request() with { Slug = "manage" }, _cancellationToken);

        result.Error.Should().Contain("reserved");
    }

    [Fact]
    public async Task A_taken_subdomain_is_refused()
    {
        _store.AddClient("bella");

        var result = await Handler().HandleAsync(Request(), _cancellationToken);

        result.Error.Should().Contain("already used");
        _store.Clients.Should().HaveCount(1);
        _audit.Entries.Should().BeEmpty("only successful changes are audited");
    }

    [Theory]
    [InlineData("-bella")]
    [InlineData("bella salon")]
    [InlineData("bella_salon")]
    [InlineData("")]
    public async Task An_invalid_subdomain_is_refused(string slug)
    {
        var result = await Handler().HandleAsync(Request() with { Slug = slug }, _cancellationToken);

        result.Succeeded.Should().BeFalse();
        _store.Clients.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "Asia/Manila", "PHP", 1, "Main", "business name")]
    [InlineData("Bella", "Mars/Olympus", "PHP", 1, "Main", "time zone")]
    [InlineData("Bella", "Asia/Manila", "PESO", 1, "Main", "currency")]
    [InlineData("Bella", "Asia/Manila", "PHP", 0, "Main", "branch limit")]
    [InlineData("Bella", "Asia/Manila", "PHP", 1, " ", "first branch")]
    public async Task Invalid_details_are_refused(string name, string timeZone, string currency, int branchLimit, string branchName, string expected)
    {
        var request = new CreateClientRequest(name, "bella", timeZone, currency, branchLimit, branchName, null, null);

        var result = await Handler().HandleAsync(request, _cancellationToken);

        result.Error.Should().Contain(expected);
        _store.Clients.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Ana", null)]
    [InlineData(null, "ana@example.com")]
    [InlineData("Ana", "not an email")]
    [InlineData("Ana", "Ana <ana@example.com>")]
    public async Task The_owner_needs_both_a_name_and_an_email(string? ownerName, string? ownerEmail)
    {
        var result = await Handler().HandleAsync(Request() with { OwnerName = ownerName, OwnerEmail = ownerEmail }, _cancellationToken);

        result.Error.Should().Contain("owner");
        _store.Clients.Should().BeEmpty();
    }

    [Fact]
    public async Task An_owner_email_that_already_has_an_account_is_refused_before_anything_is_created()
    {
        _accounts.TakenEmails.Add("ana@example.com");

        var result = await Handler().HandleAsync(Request() with { OwnerName = "Ana", OwnerEmail = "ana@example.com" }, _cancellationToken);

        result.Error.Should().Contain("one business only");
        _store.Clients.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_invite_keeps_the_client_and_says_so()
    {
        _accounts.InviteError = "The invite email could not be sent.";

        var result = await Handler().HandleAsync(Request() with { OwnerName = "Ana", OwnerEmail = "ana@example.com" }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        result.Value!.Warning.Should().Contain("could not be sent");
        _store.Clients.Should().ContainSingle();
    }

    [Fact]
    public async Task A_branch_name_without_letters_gets_a_plain_slug()
    {
        await Handler().HandleAsync(Request() with { FirstBranchName = "#1" }, _cancellationToken);

        _store.Branches.Single().Slug.Should().Be("1");
    }

    private CreateClientHandler Handler(HostSettings? hosts = null) =>
        new(_store, _accounts, hosts ?? new HostSettings("yourapp.com", "admin.yourapp.com"), _audit, TimeProvider.System);

    private static CreateClientRequest Request() =>
        new("Bella Salon", "bella", "Asia/Manila", "php", 2, "Quezon City", null, null);
}
