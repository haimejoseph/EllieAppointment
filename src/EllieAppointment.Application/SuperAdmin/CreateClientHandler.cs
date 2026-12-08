using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Validation;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.SuperAdmin;

/// <param name="Name">The business name.</param>
/// <param name="Slug">Becomes the default subdomain: <c>{slug}.{root domain}</c>.</param>
/// <param name="TimeZone">IANA time zone.</param>
/// <param name="Currency">ISO 4217 code.</param>
/// <param name="BranchLimit">How many active branches the plan allows.</param>
/// <param name="FirstBranchName">Every client starts with one branch.</param>
/// <param name="OwnerName">With <paramref name="OwnerEmail"/>, invites the owner now; both empty to invite later.</param>
/// <param name="OwnerEmail">The owner's sign-in email.</param>
/// <param name="Design">The site's design, with its default colors; the super-admin can switch it later.</param>
public sealed record CreateClientRequest(
    string Name,
    string Slug,
    string TimeZone,
    string Currency,
    int BranchLimit,
    string FirstBranchName,
    string? OwnerName,
    string? OwnerEmail,
    SiteDesign Design = SiteDesign.Fresh);

/// <param name="ClientId">The new client.</param>
/// <param name="Warning">Set when the client was created but the owner invite could not be sent.</param>
public sealed record CreatedClient(Guid ClientId, string? Warning);

/// <summary>
/// Creates a client with its default subdomain (verified and primary), its first branch, and its site design, and
/// optionally invites its owner.
/// </summary>
public sealed class CreateClientHandler(
    IClientAdministrationStore store,
    IAdminAccounts accounts,
    HostSettings hosts,
    IAuditLog audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Subdomains kept for the product itself. The admin address is refused separately, whatever it is configured as.
    /// </summary>
    private static readonly HashSet<string> _reservedSlugs =
    [
        "admin", "api", "app", "www", "mail", "email", "smtp", "static", "assets", "cdn", "files", "status", "help",
        "support", "billing", "docs", "blog", "dev", "test", "staging", "super", "login", "account", "accounts",
    ];

    public async Task<Result<CreatedClient>> HandleAsync(CreateClientRequest request, CancellationToken cancellationToken)
    {
        if (!Client.IsValidName(request.Name))
        {
            return Result.Failure<CreatedClient>($"Enter the business name, up to {Client.MaxNameLength} characters.");
        }

        var slug = request.Slug.Trim().ToLowerInvariant();
        if (!Slugs.IsValid(slug))
        {
            return Result.Failure<CreatedClient>("The subdomain may use lowercase letters, digits, and hyphens (not at either end), up to 63 characters.");
        }

        var hostname = $"{slug}.{hosts.RootDomain}";
        if (_reservedSlugs.Contains(slug) || hostname == hosts.AdminHost)
        {
            return Result.Failure<CreatedClient>($"The subdomain '{slug}' is reserved. Choose another.");
        }

        if (!Client.IsValidTimeZone(request.TimeZone))
        {
            return Result.Failure<CreatedClient>("Choose a time zone from the list.");
        }

        var currency = request.Currency.Trim().ToUpperInvariant();
        if (!Client.IsValidCurrency(currency))
        {
            return Result.Failure<CreatedClient>("The currency is a three-letter code, such as PHP.");
        }

        if (!Client.IsValidBranchLimit(request.BranchLimit))
        {
            return Result.Failure<CreatedClient>($"The branch limit must be between 1 and {Client.MaxBranchLimit}.");
        }

        var branchName = request.FirstBranchName.Trim();
        if (branchName.Length is 0 or > Branch.MaxNameLength)
        {
            return Result.Failure<CreatedClient>($"Enter the first branch's name, up to {Branch.MaxNameLength} characters.");
        }

        if (!ClientTheme.IsValidDesign(request.Design))
        {
            return Result.Failure<CreatedClient>("Choose one of the three designs.");
        }

        var owner = ValidateOwner(request.OwnerName, request.OwnerEmail);
        if (!owner.Succeeded)
        {
            return Result.Failure<CreatedClient>(owner.Error!);
        }

        if (await store.IsSlugTakenAsync(slug, cancellationToken) || await store.FindHostnameOwnerAsync(hostname, cancellationToken) is not null)
        {
            return Result.Failure<CreatedClient>($"The subdomain '{slug}' is already used by another client.");
        }

        if (owner.Value is { } ownerToInvite && await accounts.IsEmailTakenAsync(ownerToInvite.Email, cancellationToken))
        {
            return Result.Failure<CreatedClient>($"{ownerToInvite.Email} already has an account. An email can belong to one business only.");
        }

        var now = timeProvider.GetUtcNow();
        var client = new Client(request.Name, slug, now, request.TimeZone, currency, request.BranchLimit);
        var domain = new ClientDomain(hostname, now, isPrimary: true, isVerified: true);
        domain.AssignToClient(client.Id);
        var branchSlug = Slugs.FromName(branchName) is { Length: > 0 } fromName ? fromName : "main";
        var branch = new Branch(branchName, branchSlug, now);
        branch.AssignToClient(client.Id);
        var theme = new ClientTheme(request.Design, now);
        theme.AssignToClient(client.Id);

        var added = await store.AddAsync(client, domain, branch, theme, cancellationToken);
        if (!added.Succeeded)
        {
            return Result.Failure<CreatedClient>(added.Error!);
        }

        await audit.RecordAsync(client.Id, AuditActions.ClientCreated, $"Added client {client.Name} at {hostname}, with the {request.Design} design.", client.Id, cancellationToken);

        if (owner.Value is not { } invite)
        {
            return Result.Of(new CreatedClient(client.Id, null));
        }

        var invited = await accounts.InviteAsync(
            new AccountInvitation(client.Id, AccountKind.Owner, invite.Email, invite.Name, client.Name), cancellationToken);
        if (invited.Succeeded)
        {
            await audit.RecordAsync(client.Id, AuditActions.AccountInvited, $"Invited {invite.Name} ({invite.Email}) as owner.", invited.Value, cancellationToken);
        }

        return Result.Of(new CreatedClient(client.Id, invited.Succeeded ? null : $"The client was created, but the owner invite failed: {invited.Error}"));
    }

    private static Result<(string Name, string Email)?> ValidateOwner(string? name, string? email)
    {
        var hasName = !string.IsNullOrWhiteSpace(name);
        var hasEmail = !string.IsNullOrWhiteSpace(email);
        if (!hasName && !hasEmail)
        {
            return Result.Of<(string, string)?>(null);
        }

        if (!hasName || name!.Trim().Length > 200)
        {
            return Result.Failure<(string, string)?>("Enter the owner's name (up to 200 characters), or leave both owner fields empty to invite later.");
        }

        if (!EmailAddresses.TryNormalize(email, out var address))
        {
            return Result.Failure<(string, string)?>("Enter the owner's email address, or leave both owner fields empty to invite later.");
        }

        return Result.Of<(string, string)?>((name.Trim(), address));
    }
}
