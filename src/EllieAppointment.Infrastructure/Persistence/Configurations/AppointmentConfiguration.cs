using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

/// <summary>
/// Appointments. Like the catalog links, every foreign key includes the client, so the database refuses an
/// appointment that points at another client's branch, staff member, or customer. The double-booking guard (an
/// exclusion constraint on each staff member's taken time) is created in the migration, because EF Core cannot
/// describe it; <see cref="ExclusionConstraintName"/> lets the store recognize its refusals.
/// </summary>
internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public const string ExclusionConstraintName = "ex_appointments_staff_time";

    /// <summary>A SHA-256 hash as lower-case hex.</summary>
    public const int HashLength = 64;

    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("appointments", table =>
        {
            table.HasCheckConstraint("ck_appointments_times", "start_utc < end_utc AND blocked_start_utc <= start_utc AND end_utc <= blocked_end_utc");
            table.HasCheckConstraint("ck_appointments_status", StatusCheck("status", Enum.GetNames<AppointmentStatus>()));
            table.HasCheckConstraint(
                "ck_appointments_cancelled_by",
                $"(status = 'Cancelled') = (cancelled_by IS NOT NULL) AND (cancelled_by IS NULL OR {StatusCheck("cancelled_by", Enum.GetNames<CancelledBy>())})");
            table.HasCheckConstraint("ck_appointments_follow_up_outcome", FollowUpOutcomeCheck);
        });
        builder.Property(appointment => appointment.Id).ValueGeneratedNever();
        builder.Property(appointment => appointment.Status).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Property(appointment => appointment.CustomerName).HasMaxLength(Customer.MaxNameLength);
        builder.Property(appointment => appointment.CustomerEmail).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(appointment => appointment.CustomerMobile).HasMaxLength(Customer.MaxMobileLength);
        builder.Property(appointment => appointment.Notes).HasMaxLength(Appointment.MaxNotesLength);
        builder.Property(appointment => appointment.CodeHash).HasMaxLength(HashLength);
        builder.Property(appointment => appointment.ManageTokenHash).HasMaxLength(HashLength);
        builder.Property(appointment => appointment.ReminderTokenHash).HasMaxLength(HashLength);
        builder.Property(appointment => appointment.CancelledBy).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.ComplexProperty(appointment => appointment.FollowUp, MapFollowUp);
        builder.Ignore(appointment => appointment.BlockedTime);
        builder.Ignore(appointment => appointment.CodeAttemptsLeft);

        builder.HasAlternateKey(appointment => new { appointment.ClientId, appointment.Id });

        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(appointment => new { appointment.ClientId, appointment.BranchId })
            .HasPrincipalKey(branch => new { branch.ClientId, branch.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Staff>().WithMany()
            .HasForeignKey(appointment => new { appointment.ClientId, appointment.StaffId })
            .HasPrincipalKey(member => new { member.ClientId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany()
            .HasForeignKey(appointment => new { appointment.ClientId, appointment.CustomerId })
            .HasPrincipalKey(customer => new { customer.ClientId, customer.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(appointment => appointment.Services).WithOne()
            .HasForeignKey(line => new { line.ClientId, line.AppointmentId })
            .HasPrincipalKey(appointment => new { appointment.ClientId, appointment.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(appointment => new { appointment.StaffId, appointment.StartUtc });
        builder.HasIndex(appointment => new { appointment.BranchId, appointment.StartUtc });
        builder.HasIndex(appointment => new { appointment.BranchId, appointment.CreatedUtc });
        builder.HasIndex(appointment => appointment.ManageTokenHash).IsUnique();
        builder.HasIndex(appointment => appointment.ReminderTokenHash).IsUnique();

        // The background jobs' searches across clients: reminders to send, requests that ran out, holds to expire,
        // appointments to complete, and unfinished requests to delete.
        builder.HasIndex(appointment => appointment.StartUtc)
            .HasFilter("status = 'Confirmed' AND reminder_sent_utc IS NULL")
            .HasDatabaseName("ix_appointments_reminder_due");
        builder.HasIndex(appointment => appointment.HoldExpiresUtc, "ExpiryNoticeDue")
            .HasFilter("status IN ('Unverified', 'Expired') AND expiry_notice_sent_utc IS NULL")
            .HasDatabaseName("ix_appointments_expiry_notice_due");
        builder.HasIndex(appointment => appointment.HoldExpiresUtc, "HoldRunning")
            .HasFilter("status = 'Unverified'")
            .HasDatabaseName("ix_appointments_hold_running");
        builder.HasIndex(appointment => appointment.EndUtc)
            .HasFilter("status = 'Confirmed'")
            .HasDatabaseName("ix_appointments_to_complete");
        builder.HasIndex(appointment => appointment.CreatedUtc)
            .HasFilter("status IN ('Unverified', 'Expired')")
            .HasDatabaseName("ix_appointments_unfinished_created");

        // Also ix_appointments_client_id_email_created on (client_id, lower(customer_email), created_utc), for the
        // requests-per-email limit and a customer's data; EF Core cannot describe an index on an expression, so the
        // AddPerformanceIndexes migration creates it in SQL.
    }

    internal static readonly string FollowUpOutcomeCheck = StatusCheck("follow_up_outcome", Enum.GetNames<FollowUpOutcome>());

    /// <summary>The business's follow-up note, as <c>follow_up_*</c> columns on the appointment or inquiry.</summary>
    internal static void MapFollowUp(ComplexPropertyBuilder<FollowUp> followUp)
    {
        followUp.Property(note => note.Outcome).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        followUp.Property(note => note.Notes).HasMaxLength(FollowUp.MaxNotesLength);
    }

    internal static string StatusCheck(string column, IEnumerable<string> values) =>
        $"{column} IN ({string.Join(", ", values.Select(value => $"'{value}'"))})";
}

internal sealed class AppointmentServiceConfiguration : IEntityTypeConfiguration<AppointmentService>
{
    public void Configure(EntityTypeBuilder<AppointmentService> builder)
    {
        builder.ToTable("appointment_services", table => table.HasCheckConstraint(
            "ck_appointment_services_minutes",
            "duration_minutes > 0 AND buffer_before_minutes >= 0 AND buffer_after_minutes >= 0"));
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.ServiceName).HasMaxLength(Service.MaxNameLength);
        builder.Property(line => line.Price).HasPrecision(12, 2);

        builder.HasOne<Service>().WithMany()
            .HasForeignKey(line => new { line.ClientId, line.ServiceId })
            .HasPrincipalKey(service => new { service.ClientId, service.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.Property(customer => customer.Id).ValueGeneratedNever();
        builder.Property(customer => customer.Name).HasMaxLength(Customer.MaxNameLength);
        builder.Property(customer => customer.Email).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(customer => customer.NormalizedEmail).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(customer => customer.Mobile).HasMaxLength(Customer.MaxMobileLength);

        builder.HasAlternateKey(customer => new { customer.ClientId, customer.Id });
        builder.HasIndex(customer => new { customer.ClientId, customer.NormalizedEmail }).IsUnique();
    }
}

internal sealed class InquiryConfiguration : IEntityTypeConfiguration<Inquiry>
{
    public void Configure(EntityTypeBuilder<Inquiry> builder)
    {
        builder.ToTable("inquiries", table =>
        {
            table.HasCheckConstraint("ck_inquiries_kind", AppointmentConfiguration.StatusCheck("kind", Enum.GetNames<InquiryKind>()));
            table.HasCheckConstraint("ck_inquiries_follow_up_outcome", AppointmentConfiguration.FollowUpOutcomeCheck);
        });
        builder.Property(inquiry => inquiry.Id).ValueGeneratedNever();
        builder.Property(inquiry => inquiry.Kind).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Property(inquiry => inquiry.Name).HasMaxLength(Customer.MaxNameLength);
        builder.Property(inquiry => inquiry.Email).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(inquiry => inquiry.Mobile).HasMaxLength(Customer.MaxMobileLength);
        builder.Property(inquiry => inquiry.Message).HasMaxLength(Inquiry.MaxMessageLength);
        builder.ComplexProperty(inquiry => inquiry.FollowUp, AppointmentConfiguration.MapFollowUp);

        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(inquiry => new { inquiry.ClientId, inquiry.BranchId })
            .HasPrincipalKey(branch => new { branch.ClientId, branch.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Service>().WithMany()
            .HasForeignKey(inquiry => new { inquiry.ClientId, inquiry.ServiceId })
            .HasPrincipalKey(service => new { service.ClientId, service.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Staff>().WithMany()
            .HasForeignKey(inquiry => new { inquiry.ClientId, inquiry.StaffId })
            .HasPrincipalKey(member => new { member.ClientId, member.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(inquiry => new { inquiry.BranchId, inquiry.CreatedUtc });
        builder.HasIndex(inquiry => inquiry.CreatedUtc);
    }
}
