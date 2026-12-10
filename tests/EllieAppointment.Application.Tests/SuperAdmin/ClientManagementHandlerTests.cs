using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class ClientManagementHandlerTests
{
    private readonly FakeClientStore _store = new();
    private readonly FakeAccounts _accounts = new();
    private readonly FakeAuditLog _audit = new();
    private readonly HostSettings _hosts = new("yourapp.com", "admin.yourapp.com");
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Settings_are_updated()
    {
        var client = _store.AddClient("bella");

        var result = await new ClientSettingsHandler(_store, _audit, TimeProvider.System).UpdateAsync(
            new UpdateClientRequest(client.Id, "Bella Spa", "Asia/Singapore", "sgd", 4, 10, 12), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        (client.Name, client.TimeZone, client.Currency, client.BranchLimit, client.GraceDays, client.StaffLimit).Should().Be(("Bella Spa", "Asia/Singapore", "SGD", 4, 10, 12));
    }

    [Fact]
    public async Task The_staff_limit_cannot_go_below_the_active_staff()
    {
        var client = _store.AddClient("bella");
        _store.ActiveStaff = 5;
        var handler = new ClientSettingsHandler(_store, _audit, TimeProvider.System);

        var refused = await handler.UpdateAsync(new UpdateClientRequest(client.Id, "Bella", "Asia/Manila", "PHP", 1, 7, 4), _cancellationToken);
        var zero = await handler.UpdateAsync(new UpdateClientRequest(client.Id, "Bella", "Asia/Manila", "PHP", 1, 7, 0), _cancellationToken);
        var exact = await handler.UpdateAsync(new UpdateClientRequest(client.Id, "Bella", "Asia/Manila", "PHP", 1, 7, 5), _cancellationToken);

        refused.Error.Should().Contain("5 active staff");
        zero.Error.Should().Contain("staff limit");
        exact.Succeeded.Should().BeTrue();
        client.StaffLimit.Should().Be(5);
        _audit.Entries.Single().Summary.Should().Contain("staff limit 5");
    }

    [Fact]
    public async Task The_branch_limit_cannot_go_below_the_active_branches()
    {
        var client = _store.AddClient("bella", activeBranches: 3, branchLimit: 3);

        var result = await new ClientSettingsHandler(_store, _audit, TimeProvider.System).UpdateAsync(
            new UpdateClientRequest(client.Id, "Bella", "Asia/Manila", "PHP", 2, 7, null), _cancellationToken);

        result.Error.Should().Contain("3 active branches");
        client.BranchLimit.Should().Be(3);
        client.Name.Should().Be("Client bella", "nothing is changed when the request is refused");
    }

    [Fact]
    public async Task The_posts_module_is_switched_on_with_its_own_picture_space()
    {
        var client = _store.AddClient("bella");
        var handler = new ClientSettingsHandler(_store, _audit, TimeProvider.System);

        var result = await handler.UpdatePostsModuleAsync(client.Id, enabled: true, 500, _cancellationToken);
        var refused = await handler.UpdatePostsModuleAsync(client.Id, enabled: false, 0, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        refused.Error.Should().Contain("between 1 and");
        (client.PostsEnabled, client.PostStorageMegabytes).Should().Be((true, (int?)500));
        _audit.Entries.Should().ContainSingle().Which.Summary.Should().Be("Posts on, picture space 500 MB.");
    }

    [Fact]
    public async Task Status_changes_follow_the_client_rules()
    {
        var client = _store.AddClient("bella");
        var handler = new ClientSettingsHandler(_store, _audit, TimeProvider.System);

        (await handler.ChangeStatusAsync(client.Id, ClientStatus.Suspended, _cancellationToken)).Succeeded.Should().BeTrue();
        (await handler.ChangeStatusAsync(client.Id, ClientStatus.Suspended, _cancellationToken)).Succeeded.Should().BeFalse();
        (await handler.ChangeStatusAsync(client.Id, ClientStatus.Active, _cancellationToken)).Succeeded.Should().BeTrue();
        client.Status.Should().Be(ClientStatus.Active);
    }

    [Fact]
    public async Task A_missing_client_is_a_normal_failure()
    {
        var result = await new ClientSettingsHandler(_store, _audit, TimeProvider.System).ChangeStatusAsync(Guid.NewGuid(), ClientStatus.Suspended, _cancellationToken);

        result.Error.Should().Contain("no longer exists");
    }

    [Fact]
    public async Task A_custom_domain_is_added_unverified()
    {
        var client = _store.AddClient("bella");

        var result = await DomainsHandler().AddAsync(client.Id, "BellaSalon.com", _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _store.Domains.Should().ContainSingle(domain => domain.Hostname == "bellasalon.com" && !domain.IsVerified && !domain.IsPrimary);
    }

    [Theory]
    [InlineData("yourapp.com")]
    [InlineData("www.yourapp.com")]
    [InlineData("other.yourapp.com")]
    [InlineData("admin.yourapp.com")]
    [InlineData("localhost")]
    [InlineData("https://bellasalon.com/path")]
    public async Task Product_addresses_and_invalid_domains_are_refused(string hostname)
    {
        var client = _store.AddClient("bella");

        var result = await DomainsHandler().AddAsync(client.Id, hostname, _cancellationToken);

        result.Succeeded.Should().BeFalse();
        _store.Domains.Should().ContainSingle();
    }

    [Fact]
    public async Task A_domain_of_another_client_is_refused()
    {
        var bella = _store.AddClient("bella");
        var other = _store.AddClient("other");
        await DomainsHandler().AddAsync(other.Id, "bellasalon.com", _cancellationToken);

        var result = await DomainsHandler().AddAsync(bella.Id, "bellasalon.com", _cancellationToken);

        result.Error.Should().Contain("another client");
    }

    [Fact]
    public async Task A_domain_is_verified_then_made_the_main_address()
    {
        var client = _store.AddClient("bella");
        await DomainsHandler().AddAsync(client.Id, "bellasalon.com", _cancellationToken);
        var custom = _store.Domains.Single(domain => domain.Hostname == "bellasalon.com");

        (await DomainsHandler().VerifyAsync(client.Id, custom.Id, _cancellationToken)).Succeeded.Should().BeTrue();
        (await DomainsHandler().MakePrimaryAsync(client.Id, custom.Id, _cancellationToken)).Succeeded.Should().BeTrue();

        _store.Domains.Single(domain => domain.IsPrimary).Should().Be(custom);
        _audit.Entries.Select(entry => entry.Summary).Should().Equal(
            "Added the hostname bellasalon.com (not verified yet).", "Marked bellasalon.com as verified.", "Made bellasalon.com the main address.");
    }

    [Fact]
    public async Task Account_help_is_audited_with_the_persons_name()
    {
        var client = _store.AddClient("bella");
        var userId = Guid.NewGuid();
        _accounts.Existing.Add(new AdminAccountInfo(userId, client.Id, "Ana Cruz", "ana@example.com", AccountKind.Owner, true, true, false));

        await new ClientAccountsHandler(_store, _accounts, _audit).ResetAuthenticatorAsync(userId, _cancellationToken);

        _audit.Entries.Should().Equal((client.Id, "account.authenticator_reset", "Reset the authenticator of Ana Cruz (ana@example.com).", userId));
    }

    [Fact]
    public async Task Status_changes_are_audited()
    {
        var client = _store.AddClient("bella");

        await new ClientSettingsHandler(_store, _audit, TimeProvider.System).ChangeStatusAsync(client.Id, ClientStatus.Suspended, _cancellationToken);
        await new ClientSettingsHandler(_store, _audit, TimeProvider.System).ChangeStatusAsync(client.Id, ClientStatus.Suspended, _cancellationToken);

        _audit.Entries.Should().Equal((client.Id, "client.status_changed", "Changed the status to Suspended.", client.Id));
    }

    [Fact]
    public async Task The_owner_is_invited_once()
    {
        var client = _store.AddClient("bella");
        var handler = new ClientAccountsHandler(_store, _accounts, _audit);

        var result = await handler.InviteOwnerAsync(client.Id, " Ana Cruz ", "ana@example.com", _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _accounts.Invited.Single().Invitation.Should().Be(new AccountInvitation(client.Id, AccountKind.Owner, "ana@example.com", "Ana Cruz", client.Name));

        _accounts.Existing.Add(new AdminAccountInfo(Guid.NewGuid(), client.Id, "Ana Cruz", "ana@example.com", AccountKind.Owner, false, false, false));
        (await handler.InviteOwnerAsync(client.Id, "Ben", "ben@example.com", _cancellationToken)).Error.Should().Contain("already has an owner");
    }

    [Fact]
    public async Task An_owner_invite_needs_a_free_email_and_an_existing_client()
    {
        var client = _store.AddClient("bella");
        _accounts.TakenEmails.Add("ana@example.com");
        var handler = new ClientAccountsHandler(_store, _accounts, _audit);

        (await handler.InviteOwnerAsync(client.Id, "Ana", "ana@example.com", _cancellationToken)).Error.Should().Contain("one business only");
        (await handler.InviteOwnerAsync(Guid.NewGuid(), "Ana", "new@example.com", _cancellationToken)).Error.Should().Contain("no longer exists");
        (await handler.InviteOwnerAsync(client.Id, "Ana", "nope", _cancellationToken)).Error.Should().Contain("email");
        (await handler.InviteOwnerAsync(client.Id, " ", "new@example.com", _cancellationToken)).Error.Should().Contain("name");
        _accounts.Invited.Should().BeEmpty();
    }

    private ClientDomainsHandler DomainsHandler() => new(_store, _hosts, _audit, TimeProvider.System);
}
