using EllieAppointment.Domain.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.ActorName).HasMaxLength(AuditEntry.MaxActorNameLength);
        builder.Property(entry => entry.Action).HasMaxLength(AuditEntry.MaxActionLength);
        builder.Property(entry => entry.Summary).HasMaxLength(AuditEntry.MaxSummaryLength);

        // No foreign keys: an entry outlives the client, user, or payment it mentions.
        builder.HasIndex(entry => entry.OccurredUtc);
        builder.HasIndex(entry => new { entry.ClientId, entry.OccurredUtc });
    }
}
