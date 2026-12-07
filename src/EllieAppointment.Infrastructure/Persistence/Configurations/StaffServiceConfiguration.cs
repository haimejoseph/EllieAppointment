using EllieAppointment.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

/// <summary>Like <see cref="BranchServiceConfiguration"/>, the foreign keys include the client.</summary>
internal sealed class StaffServiceConfiguration : IEntityTypeConfiguration<StaffService>
{
    public void Configure(EntityTypeBuilder<StaffService> builder)
    {
        builder.ToTable("staff_services");
        builder.Property(link => link.Id).ValueGeneratedNever();

        builder.HasOne<Staff>().WithMany()
            .HasForeignKey(link => new { link.ClientId, link.StaffId })
            .HasPrincipalKey(member => new { member.ClientId, member.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Service>().WithMany()
            .HasForeignKey(link => new { link.ClientId, link.ServiceId })
            .HasPrincipalKey(service => new { service.ClientId, service.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(link => new { link.StaffId, link.ServiceId }).IsUnique();
    }
}
