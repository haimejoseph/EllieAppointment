using EllieAppointment.Domain.Catalog;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.Property(service => service.Id).ValueGeneratedNever();
        builder.Property(service => service.Name).HasMaxLength(Service.MaxNameLength);
        builder.Property(service => service.Description).HasMaxLength(Service.MaxDescriptionLength);
        builder.Property(service => service.Price).HasPrecision(12, 2);

        builder.HasOne<Client>().WithMany().HasForeignKey(service => service.ClientId).OnDelete(DeleteBehavior.Restrict);

        // The target of client-checked links (see BranchServiceConfiguration).
        builder.HasAlternateKey(service => new { service.ClientId, service.Id });
    }
}
