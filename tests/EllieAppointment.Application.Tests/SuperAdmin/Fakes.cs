using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.Tests.SuperAdmin;

internal sealed class FakeClientStore : IClientAdministrationStore
{
    public List<Client> Clients { get; } = [];

    public List<ClientDomain> Domains { get; } = [];

    public List<Branch> Branches { get; } = [];

    public List<ClientTheme> Themes { get; } = [];

    public Task<IReadOnlyList<ClientSummary>> ListAsync(string? search, ClientStatus? status, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<ClientDetails?> GetAsync(Guid clientId, CancellationToken cancellationToken) =>
        Task.FromResult(Clients.SingleOrDefault(client => client.Id == clientId) is { } client
            ? new ClientDetails(
                client.Id, client.Name, client.Slug, client.Status, client.TimeZone, client.Currency, client.BranchLimit, client.StaffLimit, ActiveStaff, client.CreatedUtc,
                client.BillingAnchor, client.PaidUntil, client.GraceDays, SubscriptionState.Paid, [], [], client.PostsEnabled, client.PostStorageMegabytes, 0, client.CancelledUtc, client.DataErasedUtc)
            : null);

    public Task<bool> IsSlugTakenAsync(string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Clients.Any(client => client.Slug == slug));

    public Task<Guid?> FindHostnameOwnerAsync(string hostname, CancellationToken cancellationToken) =>
        Task.FromResult(Domains.Where(domain => domain.Hostname == hostname).Select(domain => (Guid?)domain.ClientId).SingleOrDefault());

    public Task<Result> AddAsync(Client client, ClientDomain defaultDomain, Branch firstBranch, ClientTheme theme, CancellationToken cancellationToken)
    {
        Clients.Add(client);
        Domains.Add(defaultDomain);
        Branches.Add(firstBranch);
        Themes.Add(theme);
        return Task.FromResult(Result.Success);
    }

    public Task<(string ClientName, ClientTheme Theme)?> GetThemeAsync(Guid clientId, CancellationToken cancellationToken) =>
        Task.FromResult<(string, ClientTheme)?>(Clients.SingleOrDefault(client => client.Id == clientId) is { } client
            ? (client.Name, Themes.SingleOrDefault(theme => theme.ClientId == clientId) ?? ClientTheme.Default(clientId))
            : null);

    /// <summary>Set to make every theme save fail as a lost race would, after the change ran.</summary>
    public string? ThemeSaveFailure { get; set; }

    public Task<Result> UpdateThemeAsync(Guid clientId, Func<ClientTheme, Result> change, CancellationToken cancellationToken)
    {
        if (Clients.All(client => client.Id != clientId))
        {
            return Task.FromResult(Result.Failure("That client no longer exists."));
        }

        if (ThemeSaveFailure is { } failure)
        {
            var copy = ClientTheme.Default(clientId);
            change(copy);
            return Task.FromResult(Result.Failure(failure));
        }

        if (Themes.SingleOrDefault(theme => theme.ClientId == clientId) is not { } saved)
        {
            saved = new ClientTheme(SiteDesign.Fresh, DateTimeOffset.UnixEpoch);
            saved.AssignToClient(clientId);
            Themes.Add(saved);
        }

        return Task.FromResult(change(saved));
    }

    /// <summary>The active staff every client has, for limit checks.</summary>
    public int ActiveStaff { get; set; }

    public Task<Result> UpdateAsync(Guid clientId, Func<Client, ClientUsage, Result> change, CancellationToken cancellationToken) =>
        Task.FromResult(Clients.SingleOrDefault(client => client.Id == clientId) is { } client
            ? change(client, new ClientUsage(Branches.Count(branch => branch.ClientId == clientId && branch.IsActive), ActiveStaff))
            : Result.Failure("That client no longer exists."));

    public Task<Result> UpdateDomainsAsync(Guid clientId, Func<ClientDomainSet, Result> change, CancellationToken cancellationToken)
    {
        var set = new ClientDomainSet(clientId, Domains.Where(domain => domain.ClientId == clientId));
        var result = change(set);
        if (result.Succeeded)
        {
            Domains.AddRange(set.Added);
            Domains.RemoveAll(set.Removed.Contains);
        }

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<OverdueClient>> FlagOverdueAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OverdueClient>>(Clients
            .Where(client => client.FlagIfOverdue(now))
            .Select(client => new OverdueClient(client.Id, client.Name, client.PaidUntil))
            .ToList());

    public Client AddClient(string slug, int activeBranches = 1, int branchLimit = 1, DateTimeOffset? createdUtc = null)
    {
        var now = createdUtc ?? DateTimeOffset.UtcNow;
        var client = new Client($"Client {slug}", slug, now, branchLimit: branchLimit);
        Clients.Add(client);
        var domain = new ClientDomain($"{slug}.yourapp.com", now, isPrimary: true, isVerified: true);
        domain.AssignToClient(client.Id);
        Domains.Add(domain);
        for (var index = 0; index < activeBranches; index++)
        {
            var branch = new Branch($"Branch {index}", $"branch-{index}", now);
            branch.AssignToClient(client.Id);
            Branches.Add(branch);
        }

        return client;
    }
}

internal sealed class FakeAccounts : IAdminAccounts
{
    public List<(AccountInvitation Invitation, Guid Id)> Invited { get; } = [];

    public List<AdminAccountInfo> Existing { get; } = [];

    public HashSet<string> TakenEmails { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? InviteError { get; set; }

    public Task<IReadOnlyList<AdminAccountInfo>> ListForClientAsync(Guid clientId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AdminAccountInfo>>(Existing);

    public Task<AdminAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Existing.SingleOrDefault(account => account.Id == userId));

    public List<string> SuperAdminEmails { get; } = [];

    public Task<bool> IsEmailTakenAsync(string email, CancellationToken cancellationToken) => Task.FromResult(TakenEmails.Contains(email));

    public Task<IReadOnlyList<string>> ListSuperAdminEmailsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(SuperAdminEmails);

    public Task<Result<Guid>> InviteAsync(AccountInvitation invitation, CancellationToken cancellationToken)
    {
        if (InviteError is not null)
        {
            return Task.FromResult(Result.Failure<Guid>(InviteError));
        }

        var id = Guid.NewGuid();
        Invited.Add((invitation, id));
        return Task.FromResult(Result.Of(id));
    }

    public List<Guid> Removed { get; } = [];

    public Task<Result> ResendInviteAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Result.Success);

    public Task<Result> RemoveAsync(Guid userId, CancellationToken cancellationToken)
    {
        Removed.Add(userId);
        return Task.FromResult(Result.Success);
    }

    public Task<Result> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Result.Success);
}

internal sealed class FakeAuditLog : IAuditLog
{
    public List<(Guid? ClientId, string Action, string Summary, Guid? TargetId)> Entries { get; } = [];

    public Task RecordAsync(Guid? clientId, string action, string summary, Guid? targetId, CancellationToken cancellationToken, CurrentAdminInfo? actor = null)
    {
        Entries.Add((clientId, action, summary, targetId));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEntryInfo>> ListAsync(Guid? clientId, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
}
