using EllieAppointment.Domain.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

/// <summary>
/// The email outbox. No foreign key to the client: a finished row is only a count, and deleting a client must not
/// wait for it. The partial index serves the worker's "next due" query; the others the daily count and cleanup.
/// </summary>
internal sealed class OutboxEmailConfiguration : IEntityTypeConfiguration<OutboxEmail>
{
    public void Configure(EntityTypeBuilder<OutboxEmail> builder)
    {
        builder.ToTable("email_outbox", table =>
        {
            table.HasCheckConstraint("ck_email_outbox_status", AppointmentConfiguration.StatusCheck("status", Enum.GetNames<OutboxStatus>()));
            table.HasCheckConstraint("ck_email_outbox_kind", AppointmentConfiguration.StatusCheck("kind", Enum.GetNames<EmailKind>()));

            // Content is kept only while the email waits: a sent code or link must not stay readable.
            table.HasCheckConstraint(
                "ck_email_outbox_content",
                "(status = 'Pending' AND to_address IS NOT NULL AND subject IS NOT NULL AND text_body IS NOT NULL AND html_body IS NOT NULL) "
                + "OR (status <> 'Pending' AND to_address IS NULL AND subject IS NULL AND text_body IS NULL AND html_body IS NULL "
                + "AND sender_name IS NULL AND reply_to IS NULL)");
        });
        builder.Property(email => email.Id).ValueGeneratedNever();
        builder.Property(email => email.Kind).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Property(email => email.Status).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Property(email => email.ToAddress).HasMaxLength(SchemaLimits.EmailLength);
        builder.Property(email => email.ReplyTo).HasMaxLength(SchemaLimits.EmailLength);
        builder.Property(email => email.SenderName).HasMaxLength(OutboxEmail.MaxSenderNameLength);
        builder.Property(email => email.Subject).HasMaxLength(OutboxEmail.MaxSubjectLength);
        builder.Property(email => email.LastError).HasMaxLength(OutboxEmail.MaxErrorLength);
        builder.Property(email => email.ProviderMessageId).HasMaxLength(100);
        builder.Ignore(email => email.Content);

        builder.HasIndex(email => new { email.Priority, email.NextAttemptUtc })
            .HasFilter("status = 'Pending'")
            .HasDatabaseName("ix_email_outbox_due");
        builder.HasIndex(email => email.SentUtc);
        builder.HasIndex(email => email.FinishedUtc);
        builder.HasIndex(email => new { email.Kind, email.CreatedUtc });
    }
}
