using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class ClientDomainConfiguration : IEntityTypeConfiguration<ClientDomain>
{
    public void Configure(EntityTypeBuilder<ClientDomain> builder)
    {
        builder.Property(domain => domain.Id).ValueGeneratedNever();
        builder.Property(domain => domain.Hostname).HasMaxLength(SchemaLimits.HostnameLength);

        builder.HasOne<Client>().WithMany().HasForeignKey(domain => domain.ClientId).OnDelete(DeleteBehavior.Restrict);

        // A hostname serves one client only, across all clients.
        builder.HasIndex(domain => domain.Hostname).IsUnique();
        builder.HasIndex(domain => domain.ClientId).IsUnique().HasFilter("is_primary").HasDatabaseName("ix_client_domains_one_primary_per_client");
    }
}
