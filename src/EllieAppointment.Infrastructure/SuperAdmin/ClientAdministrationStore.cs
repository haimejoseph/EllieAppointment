using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.SuperAdmin;

/// <summary>
/// System access, because the super-admin works across all clients. A new context per call, since interactive
/// screens live for a long time and must not keep one context (and its tracked rows) open.
/// </summary>
internal sealed class ClientAdministrationStore(ISystemDbContextFactory systemDbContextFactory, TimeProvider timeProvider) : IClientAdministrationStore
{
    public async Task<IReadOnlyList<ClientSummary>> ListAsync(string? search, ClientStatus? status, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var clients = context.Clients.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLike(search.Trim())}%";
            clients = clients.Where(client =>
                EF.Functions.ILike(client.Name, pattern, "\\")
                || EF.Functions.ILike(client.Slug, pattern, "\\")
                || context.ClientDomains.Any(domain => domain.ClientId == client.Id && EF.Functions.ILike(domain.Hostname, pattern, "\\")));
        }

        if (status is { } wanted)
        {
            clients = clients.Where(client => client.Status == wanted);
        }

        var rows = await clients
            .OrderBy(client => client.Name)
            .Select(client => new
            {
                client.Id,
                client.Name,
                client.Slug,
                client.Status,
                PrimaryHostname = context.ClientDomains.Where(domain => domain.ClientId == client.Id && domain.IsPrimary).Select(domain => domain.Hostname).FirstOrDefault(),
                ActiveBranches = context.Branches.Count(branch => branch.ClientId == client.Id && branch.IsActive),
                client.BranchLimit,
                client.CreatedUtc,
                client.TimeZone,
                client.PaidUntil,
                client.GraceDays,
            })
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        return rows
            .Select(row => new ClientSummary(
                row.Id, row.Name, row.Slug, row.Status, row.PrimaryHostname, row.ActiveBranches, row.BranchLimit, row.CreatedUtc, row.PaidUntil,
                Client.SubscriptionOn(row.PaidUntil, row.GraceDays, Client.LocalDate(row.TimeZone, now))))
            .ToList();
    }

    public async Task<ClientDetails?> GetAsync(Guid clientId, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var client = await context.Clients.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == clientId, cancellationToken);
        if (client is null)
        {
            return null;
        }

        var domains = await context.ClientDomains.AsNoTracking()
            .Where(domain => domain.ClientId == clientId)
            .OrderByDescending(domain => domain.IsPrimary).ThenBy(domain => domain.Hostname)
            .Select(domain => new ClientDomainInfo(domain.Id, domain.Hostname, domain.IsPrimary, domain.IsVerified))
            .ToListAsync(cancellationToken);

        var branches = await context.Branches.AsNoTracking()
            .Where(branch => branch.ClientId == clientId)
            .OrderByDescending(branch => branch.IsActive).ThenBy(branch => branch.Name)
            .Select(branch => new BranchInfo(branch.Id, branch.Name, branch.Slug, branch.IsActive))
            .ToListAsync(cancellationToken);

        var activeStaff = await context.Staff.CountAsync(member => member.ClientId == clientId && member.IsActive, cancellationToken);
        var postImageBytes = await context.PostImages.Where(image => image.ClientId == clientId).SumAsync(image => image.SizeBytes, cancellationToken);

        return new ClientDetails(
            client.Id, client.Name, client.Slug, client.Status, client.TimeZone, client.Currency, client.BranchLimit, client.StaffLimit, activeStaff, client.CreatedUtc,
            client.BillingAnchor, client.PaidUntil, client.GraceDays, client.SubscriptionOn(client.LocalDate(timeProvider.GetUtcNow())),
            domains, branches, client.PostsEnabled, client.PostStorageMegabytes, postImageBytes, client.CancelledUtc, client.DataErasedUtc);
    }

    public async Task<bool> IsSlugTakenAsync(string slug, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Clients.AnyAsync(client => client.Slug == slug, cancellationToken);
    }

    public async Task<Guid?> FindHostnameOwnerAsync(string hostname, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.ClientDomains
            .Where(domain => domain.Hostname == hostname)
            .Select(domain => (Guid?)domain.ClientId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Result> AddAsync(Client client, ClientDomain defaultDomain, Branch firstBranch, ClientTheme theme, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        context.AddRange(client, defaultDomain, firstBranch, theme);
        return await SaveAsync(context, cancellationToken);
    }

    public async Task<(string ClientName, ClientTheme Theme)?> GetThemeAsync(Guid clientId, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var name = await context.Clients.Where(client => client.Id == clientId).Select(client => client.Name).SingleOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return null;
        }

        var theme = await context.ClientThemes.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.ClientId == clientId, cancellationToken);
        return (name, theme ?? ClientTheme.Default(clientId));
    }

    public async Task<Result> UpdateThemeAsync(Guid clientId, Func<ClientTheme, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        if (!await context.Clients.AnyAsync(client => client.Id == clientId, cancellationToken))
        {
            return Result.Failure("That client no longer exists.");
        }

        var theme = await context.ClientThemes.SingleOrDefaultAsync(candidate => candidate.ClientId == clientId, cancellationToken);
        if (theme is null)
        {
            theme = new ClientTheme(SiteDesign.Fresh, timeProvider.GetUtcNow());
            theme.AssignToClient(clientId);
            context.ClientThemes.Add(theme);
        }

        var changed = change(theme);
        if (!changed.Succeeded)
        {
            return changed;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure("Someone else saved this design at the same time. Reload the page and try again.");
        }
    }

    public async Task<Result> UpdateAsync(Guid clientId, Func<Client, ClientUsage, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var client = await context.Clients.SingleOrDefaultAsync(candidate => candidate.Id == clientId, cancellationToken);
        if (client is null)
        {
            return Result.Failure("That client no longer exists.");
        }

        var usage = new ClientUsage(
            await context.Branches.CountAsync(branch => branch.ClientId == clientId && branch.IsActive, cancellationToken),
            await context.Staff.CountAsync(member => member.ClientId == clientId && member.IsActive, cancellationToken));
        var changed = change(client, usage);
        return changed.Succeeded ? await SaveAsync(context, cancellationToken) : changed;
    }

    public async Task<Result> UpdateDomainsAsync(Guid clientId, Func<ClientDomainSet, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        if (!await context.Clients.AnyAsync(client => client.Id == clientId, cancellationToken))
        {
            return Result.Failure("That client no longer exists.");
        }

        var domains = new ClientDomainSet(clientId, await context.ClientDomains.Where(domain => domain.ClientId == clientId).ToListAsync(cancellationToken));
        var changed = change(domains);
        if (!changed.Succeeded)
        {
            return changed;
        }

        context.ClientDomains.AddRange(domains.Added);
        context.ClientDomains.RemoveRange(domains.Removed);

        // The database allows one main hostname per client and checks each row as it is written, so a new main
        // hostname is set only after the old one is cleared, in one transaction.
        var newPrimaries = context.ChangeTracker.Entries<ClientDomain>()
            .Where(entry => entry.State == EntityState.Modified && entry.Entity.IsPrimary && entry.Property(domain => domain.IsPrimary).IsModified)
            .ToList();
        if (newPrimaries.Count == 0)
        {
            return await SaveAsync(context, cancellationToken);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        newPrimaries.ForEach(entry => entry.Property(domain => domain.IsPrimary).CurrentValue = false);
        var cleared = await SaveAsync(context, cancellationToken);
        if (!cleared.Succeeded)
        {
            return cleared;
        }

        newPrimaries.ForEach(entry => entry.Property(domain => domain.IsPrimary).CurrentValue = true);
        var saved = await SaveAsync(context, cancellationToken);
        if (saved.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return saved;
    }

    public async Task<IReadOnlyList<OverdueClient>> FlagOverdueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);

        // Only clients past their paid-until date in every time zone can be overdue; the rule decides the rest.
        var latestPossible = DateOnly.FromDateTime(now.UtcDateTime).AddDays(1);
        var candidates = await context.Clients
            .Where(client => client.Status == ClientStatus.Active && client.OverdueFlaggedOn == null && client.PaidUntil < latestPossible)
            .ToListAsync(cancellationToken);

        var flagged = candidates.Where(client => client.FlagIfOverdue(now)).ToList();
        await context.SaveChangesAsync(cancellationToken);
        return flagged.Select(client => new OverdueClient(client.Id, client.Name, client.PaidUntil)).ToList();
    }

    /// <summary>The checks before saving can race with another save; the unique indexes have the last word.</summary>
    private static async Task<Result> SaveAsync(DbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure("That subdomain or hostname was just taken by another client. Choose another.");
        }
    }

    private static string EscapeLike(string text) => text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
