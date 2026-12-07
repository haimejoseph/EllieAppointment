using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

/// <summary>
/// The links carry the client in their foreign keys, so the database refuses a link between rows of two clients,
/// whatever the code does.
/// </summary>
internal sealed class BranchServiceConfiguration : IEntityTypeConfiguration<BranchService>
{
    public void Configure(EntityTypeBuilder<BranchService> builder)
    {
        builder.Property(link => link.Id).ValueGeneratedNever();

        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(link => new { link.ClientId, link.BranchId })
            .HasPrincipalKey(branch => new { branch.ClientId, branch.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Service>().WithMany()
            .HasForeignKey(link => new { link.ClientId, link.ServiceId })
            .HasPrincipalKey(service => new { service.ClientId, service.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(link => new { link.BranchId, link.ServiceId }).IsUnique();
    }
}
