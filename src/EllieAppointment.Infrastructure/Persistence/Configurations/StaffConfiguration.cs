using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class StaffConfiguration : IEntityTypeConfiguration<Staff>
{
    public void Configure(EntityTypeBuilder<Staff> builder)
    {
        builder.ToTable("staff");
        builder.Property(member => member.Id).ValueGeneratedNever();
        builder.Property(member => member.Name).HasMaxLength(Staff.MaxNameLength);
        builder.Property(member => member.Bio).HasMaxLength(Staff.MaxBioLength);
        builder.Property(member => member.PhotoKey).HasMaxLength(200);

        // Also ties the staff member to their client: the branch must be one of the same client's.
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(member => new { member.ClientId, member.BranchId })
            .HasPrincipalKey(branch => new { branch.ClientId, branch.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasAlternateKey(member => new { member.ClientId, member.Id });
    }
}
