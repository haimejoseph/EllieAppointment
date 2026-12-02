using System.Reflection;
using EllieAppointment.Application.Clients;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// One client's data: the client from <see cref="IClientContext"/>, read once when the context is created.
/// Every query is filtered to that client and every new client-owned row is given it. Without a client nothing
/// client-owned can be read or saved. PostgreSQL row-level security enforces the same rule again, so a query that
/// skips the filters still sees only this client.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options, IClientContext clientContext) : AppDbContextBase(options)
{
    public const string ClientFilter = "ClientIsolation";

    private static readonly MethodInfo _applyClientFilter =
        typeof(AppDbContext).GetMethod(nameof(ApplyClientFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

    // Guid.Empty matches no row, so "no client" hides everything instead of showing everything.
    private readonly Guid _clientId = clientContext.ClientId ?? Guid.Empty;

    /// <summary>The client this context works for, or null.</summary>
    public Guid? ClientId => _clientId == Guid.Empty ? null : _clientId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Client>().HasQueryFilter(ClientFilter, client => client.Id == _clientId);

        // The super-admin has no client, so never matches.
        modelBuilder.Entity<AppUser>().HasQueryFilter(ClientFilter, user => user.ClientId == _clientId);

        var clientOwnedTypes = modelBuilder.Model.GetEntityTypes()
            .Select(entityType => entityType.ClrType)
            .Where(typeof(ClientOwnedEntity).IsAssignableFrom)
            .ToList();

        foreach (var clientOwnedType in clientOwnedTypes)
        {
            _applyClientFilter.MakeGenericMethod(clientOwnedType).Invoke(this, [modelBuilder]);
        }
    }

    protected override void PrepareAddedClientOwnedEntity(ClientOwnedEntity entity)
    {
        if (ClientId is not { } clientId)
        {
            throw new InvalidOperationException($"Cannot save a new {entity.GetType().Name} without a current client.");
        }

        if (entity.ClientId != Guid.Empty && entity.ClientId != clientId)
        {
            throw new InvalidOperationException($"Cannot save a {entity.GetType().Name} for another client.");
        }

        entity.AssignToClient(clientId);
    }

    protected override void PrepareAddedClient(Client client) =>
        throw new InvalidOperationException("Clients are created through system access, not inside one client's context.");

    protected override void PrepareAddedUser(AppUser user) =>
        throw new InvalidOperationException("User accounts are created through Identity, which uses system access.");

    private void ApplyClientFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : ClientOwnedEntity =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(ClientFilter, entity => entity.ClientId == _clientId);
}
