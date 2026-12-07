using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.Property(branch => branch.Id).ValueGeneratedNever();
        builder.Property(branch => branch.Name).HasMaxLength(Branch.MaxNameLength);
        builder.Property(branch => branch.Slug).HasMaxLength(SchemaLimits.SlugLength);
        builder.Property(branch => branch.AddressLine).HasMaxLength(300);
        builder.Property(branch => branch.City).HasMaxLength(100);
        builder.Property(branch => branch.Province).HasMaxLength(100);
        builder.Property(branch => branch.PostalCode).HasMaxLength(20);
        builder.Property(branch => branch.Phone).HasMaxLength(SchemaLimits.PhoneLength);
        builder.Property(branch => branch.Email).HasMaxLength(SchemaLimits.EmailLength);

        // Columns rules_*; the migration gives existing branches the default rules.
        builder.ComplexProperty(branch => branch.Rules);
        builder.ToTable(table => table.HasCheckConstraint(
            "ck_branches_rules",
            "rules_minimum_notice_minutes >= 0 AND rules_cancellation_cutoff_hours >= 0 AND rules_max_days_ahead >= 1 AND rules_slot_interval_minutes >= 5"));

        builder.HasOne<Client>().WithMany().HasForeignKey(branch => branch.ClientId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(branch => new { branch.ClientId, branch.Slug }).IsUnique();
    }
}
