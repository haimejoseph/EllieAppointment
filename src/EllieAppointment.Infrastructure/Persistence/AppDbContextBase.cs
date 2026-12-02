using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// The model shared by <see cref="AppDbContext"/> (one client's data) and <see cref="SystemDbContext"/>
/// (every client's data, for the few places that need it). Both have the same tables; they differ only in
/// query filters, save rules, and the database role they connect with.
/// </summary>
public abstract class AppDbContextBase(DbContextOptions options) : DbContext(options)
{
    public DbSet<Client> Clients => Set<Client>();

    public DbSet<ClientDomain> ClientDomains => Set<ClientDomain>();

    public DbSet<Branch> Branches => Set<Branch>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CheckClientOwnership();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CheckClientOwnership();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContextBase).Assembly);

    /// <summary>Gives a new client-owned row its client, or throws when it may not be saved.</summary>
    protected abstract void PrepareAddedClientOwnedEntity(ClientOwnedEntity entity);

    /// <summary>Throws when a new <see cref="Client"/> may not be saved through this context.</summary>
    protected abstract void PrepareAddedClient(Client client);

    private void CheckClientOwnership()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.Entity, entry.State)
            {
                case (ClientOwnedEntity entity, EntityState.Added):
                    PrepareAddedClientOwnedEntity(entity);
                    break;
                case (ClientOwnedEntity, EntityState.Modified) when IsModified(entry, nameof(ClientOwnedEntity.ClientId)):
                    throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} cannot move to another client.");
                case (Client client, EntityState.Added):
                    PrepareAddedClient(client);
                    break;
                case (Client, EntityState.Modified) when IsModified(entry, nameof(Client.Id)):
                    throw new InvalidOperationException("A client's ID cannot change.");
            }
        }
    }

    private static bool IsModified(EntityEntry entry, string propertyName) => entry.Property(propertyName).IsModified;
}
