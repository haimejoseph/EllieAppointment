using System.Web;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Domain.Email;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Infrastructure.Tests.Accounts;

public sealed class AdminAccountServiceTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_invite_creates_the_account_without_a_password_and_emails_a_working_link()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var accounts = data.Get<IAdminAccounts>();
        var email = Email();

        var result = await accounts.InviteAsync(new AccountInvitation(client.Id, AccountKind.Owner, email, "Ana Cruz", "Bella Salon"), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var message = data.Emails.To(email).Should().ContainSingle().Subject;
        message.TextBody.Should().Contain("the owner of Bella Salon").And.Contain("within 7 days");
        var queued = data.Emails.QueuedTo(email).Single();
        queued.Kind.Should().Be(EmailKind.AccountLink, "invites go out ahead of other emails");
        queued.SendBefore.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));

        var link = data.Emails.LastLinkTo(email);
        link.GetLeftPart(UriPartial.Path).Should().Be("https://admin.example.com/account/accept-invite");
        var query = HttpUtility.ParseQueryString(link.Query);
        query["userId"].Should().Be(result.Value.ToString());

        await using var scope = data.Get<IServiceScopeFactory>().CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = (await userManager.FindByIdAsync(result.Value.ToString()))!;
        (user.ClientId, user.Kind, user.FullName).Should().Be((client.Id, AccountKind.Owner, "Ana Cruz"));
        (await userManager.HasPasswordAsync(user)).Should().BeFalse();
        var token = AccountLinks.DecodeToken(query["code"])!;
        (await userManager.VerifyUserTokenAsync(user, InviteTokenProvider.ProviderName, InviteTokenProvider.Purpose, token)).Should().BeTrue();
        (await userManager.VerifyUserTokenAsync(user, TokenOptions.DefaultProvider, UserManager<AppUser>.ResetPasswordTokenPurpose, token))
            .Should().BeFalse("an invite token is not a password reset token");
    }

    [Fact]
    public async Task The_accounts_of_a_client_are_listed_with_their_state()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var otherClient = await data.CreateClientAsync(_cancellationToken);
        var accounts = data.Get<IAdminAccounts>();
        var email = Email();
        await accounts.InviteAsync(new AccountInvitation(client.Id, AccountKind.Owner, email, "Ana", "Bella"), _cancellationToken);
        await accounts.InviteAsync(new AccountInvitation(otherClient.Id, AccountKind.Owner, Email(), "Other", "Other"), _cancellationToken);

        var listed = await accounts.ListForClientAsync(client.Id, _cancellationToken);

        listed.Should().ContainSingle().Which.Should().Match<AdminAccountInfo>(account =>
            account.Email == email && account.Kind == AccountKind.Owner && !account.HasPassword && !account.HasAuthenticator && !account.IsLockedOut);
    }

    [Fact]
    public async Task An_email_belongs_to_one_account()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var accounts = data.Get<IAdminAccounts>();
        var email = Email();
        await accounts.InviteAsync(new AccountInvitation(client.Id, AccountKind.Owner, email, "Ana", "Bella"), _cancellationToken);

        (await accounts.IsEmailTakenAsync(email.ToUpperInvariant(), _cancellationToken)).Should().BeTrue();
        var second = await accounts.InviteAsync(new AccountInvitation(client.Id, AccountKind.BranchManager, email, "Ana", "Bella"), _cancellationToken);
        second.Error.Should().Contain("already taken");
    }

    [Fact]
    public async Task An_invite_is_resent_only_until_a_password_is_set()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var accounts = data.Get<IAdminAccounts>();
        var email = Email();
        var invited = await accounts.InviteAsync(new AccountInvitation(client.Id, AccountKind.Owner, email, "Ana", "Bella"), _cancellationToken);

        (await accounts.ResendInviteAsync(invited.Value, _cancellationToken)).Succeeded.Should().BeTrue();
        data.Emails.To(email).Should().HaveCount(2);
        data.Emails.To(email)[1].TextBody.Should().Contain(client.Name);

        await using (var scope = data.Get<IServiceScopeFactory>().CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            await userManager.AddPasswordAsync((await userManager.FindByIdAsync(invited.Value.ToString()))!, "a long enough password");
        }

        (await accounts.ResendInviteAsync(invited.Value, _cancellationToken)).Error.Should().Contain("already accepted");
    }

    [Fact]
    public async Task Resetting_the_authenticator_turns_off_two_factor_and_ends_sessions()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var accounts = data.Get<IAdminAccounts>();
        var email = Email();
        var invited = await accounts.InviteAsync(new AccountInvitation(client.Id, AccountKind.Owner, email, "Ana", "Bella"), _cancellationToken);
        string stampBefore;
        await using (var scope = data.Get<IServiceScopeFactory>().CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = (await userManager.FindByIdAsync(invited.Value.ToString()))!;
            await userManager.ResetAuthenticatorKeyAsync(user);
            await userManager.SetTwoFactorEnabledAsync(user, true);
            stampBefore = (await userManager.GetSecurityStampAsync(user))!;
        }

        (await accounts.ResetAuthenticatorAsync(invited.Value, _cancellationToken)).Succeeded.Should().BeTrue();

        await using (var scope = data.Get<IServiceScopeFactory>().CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = (await userManager.FindByIdAsync(invited.Value.ToString()))!;
            user.TwoFactorEnabled.Should().BeFalse();
            (await userManager.GetSecurityStampAsync(user)).Should().NotBe(stampBefore);
        }

        data.Emails.To(email).Last().Subject.Should().Be("Your authenticator was reset");
    }

    [Fact]
    public async Task Missing_accounts_are_normal_failures()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var accounts = data.Get<IAdminAccounts>();

        (await accounts.ResendInviteAsync(Guid.NewGuid(), _cancellationToken)).Succeeded.Should().BeFalse();
        (await accounts.ResetAuthenticatorAsync(Guid.NewGuid(), _cancellationToken)).Succeeded.Should().BeFalse();
    }

    private static string Email() => $"u{Guid.NewGuid():N}@example.com";
}
