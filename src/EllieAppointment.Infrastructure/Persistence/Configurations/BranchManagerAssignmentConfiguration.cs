using EllieAppointment.Domain.Branches;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class BranchManagerAssignmentConfiguration : IEntityTypeConfiguration<BranchManagerAssignment>
{
    public void Configure(EntityTypeBuilder<BranchManagerAssignment> builder)
    {
        builder.ToTable("branch_managers");
        builder.Property(assignment => assignment.Id).ValueGeneratedNever();

        builder.HasOne<Branch>().WithMany().HasForeignKey(assignment => assignment.BranchId).OnDelete(DeleteBehavior.Cascade);

        // Removing a manager's account removes their branch access with it.
        builder.HasOne<AppUser>().WithMany().HasForeignKey(assignment => assignment.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(assignment => new { assignment.UserId, assignment.BranchId }).IsUnique();
        builder.HasIndex(assignment => assignment.ClientId);
    }
}
