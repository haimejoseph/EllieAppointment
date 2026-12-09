using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Audit;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Email;
using EllieAppointment.Domain.Payments;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// The model shared by <see cref="AppDbContext"/> (one client's data) and <see cref="SystemDbContext"/>
/// (every client's data, for the few places that need it). Both have the same tables; they differ only in
/// query filters, save rules, and the database role they connect with.
/// The Identity tables (users and their tokens) are part of the model, so one migration history covers everything.
/// </summary>
public abstract class AppDbContextBase(DbContextOptions options) : IdentityUserContext<AppUser, Guid>(options)
{
    public DbSet<Client> Clients => Set<Client>();

    public DbSet<ClientDomain> ClientDomains => Set<ClientDomain>();

    /// <summary>The app role may only read themes; the super-admin saves them through system access.</summary>
    public DbSet<ClientTheme> ClientThemes => Set<ClientTheme>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<BranchManagerAssignment> BranchManagerAssignments => Set<BranchManagerAssignment>();

    public DbSet<Service> Services => Set<Service>();

    public DbSet<BranchService> BranchServices => Set<BranchService>();

    public DbSet<Staff> Staff => Set<Staff>();

    public DbSet<StaffService> StaffServices => Set<StaffService>();

    public DbSet<BranchHours> BranchHours => Set<BranchHours>();

    public DbSet<StaffHours> StaffHours => Set<StaffHours>();

    public DbSet<SpecialHours> SpecialHours => Set<SpecialHours>();

    public DbSet<BranchClosure> BranchClosures => Set<BranchClosure>();

    public DbSet<BranchBlockedTime> BranchBlockedTimes => Set<BranchBlockedTime>();

    public DbSet<StaffTimeOff> StaffTimeOff => Set<StaffTimeOff>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<AppointmentService> AppointmentServices => Set<AppointmentService>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Inquiry> Inquiries => Set<Inquiry>();

    public DbSet<Post> Posts => Set<Post>();

    public DbSet<PostImage> PostImages => Set<PostImage>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>System data access only: the app role has no rights on this table.</summary>
    public DbSet<OutboxEmail> OutboxEmails => Set<OutboxEmail>();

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

    /// <summary>
    /// Fixed, not read from the app's Identity options: both contexts must build the same model whatever services
    /// they were created with. Version 3 only adds passkeys, which are not used.
    /// </summary>
    protected override Version SchemaVersion => IdentitySchemaVersions.Version2;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Lets the appointments' exclusion constraint compare staff IDs (uuid) with = inside a GiST index.
        modelBuilder.HasPostgresExtension("btree_gist");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContextBase).Assembly);
    }

    /// <summary>Gives a new client-owned row its client, or throws when it may not be saved.</summary>
    protected abstract void PrepareAddedClientOwnedEntity(ClientOwnedEntity entity);

    /// <summary>Throws when a new <see cref="Client"/> may not be saved through this context.</summary>
    protected abstract void PrepareAddedClient(Client client);

    /// <summary>Throws when a new <see cref="AppUser"/> may not be saved through this context.</summary>
    protected abstract void PrepareAddedUser(AppUser user);

    private void CheckClientOwnership()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.Entity, entry.State)
            {
                case (ClientOwnedEntity entity, EntityState.Added):
                    PrepareAddedClientOwnedEntity(entity);
                    break;
                case (ClientOwnedEntity, EntityState.Modified) when HasChanged(entry, nameof(ClientOwnedEntity.ClientId)):
                    throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} cannot move to another client.");
                case (Client client, EntityState.Added):
                    PrepareAddedClient(client);
                    break;
                case (Client, EntityState.Modified) when HasChanged(entry, nameof(Client.Id)):
                    throw new InvalidOperationException("A client's ID cannot change.");
                case (AppUser user, EntityState.Added):
                    PrepareAddedUser(user);
                    break;
                case (AppUser, EntityState.Modified) when HasChanged(entry, nameof(AppUser.ClientId)):
                    throw new InvalidOperationException("A user cannot move to another client.");
            }
        }
    }

    /// <summary>
    /// Compares values rather than trusting the modified flag: <c>DbContext.Update</c> (which Identity's store uses)
    /// flags every property, changed or not.
    /// </summary>
    private static bool HasChanged(EntityEntry entry, string propertyName)
    {
        var property = entry.Property(propertyName);
        return property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);
    }
}
