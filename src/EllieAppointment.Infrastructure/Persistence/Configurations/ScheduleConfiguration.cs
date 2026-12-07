using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

/// <summary>
/// Hours, closures, blocked time, and time off. Like the catalog links, each foreign key includes the client, so the
/// database refuses a row that points at another client's branch or staff member. Check constraints repeat the
/// domain's range rules, so a bad row cannot reach the slot engine.
/// </summary>
internal static class ScheduleConfiguration
{
    public const string ValidClockRange = "start_minute >= 0 AND start_minute < end_minute AND end_minute <= 1440";

    public static void BelongsToBranch<T>(EntityTypeBuilder<T> builder, System.Linq.Expressions.Expression<Func<T, object?>> foreignKey)
        where T : class =>
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(foreignKey)
            .HasPrincipalKey(branch => new { branch.ClientId, branch.Id })
            .OnDelete(DeleteBehavior.Cascade);

    public static void BelongsToStaff<T>(EntityTypeBuilder<T> builder, System.Linq.Expressions.Expression<Func<T, object?>> foreignKey)
        where T : class =>
        builder.HasOne<Staff>().WithMany()
            .HasForeignKey(foreignKey)
            .HasPrincipalKey(member => new { member.ClientId, member.Id })
            .OnDelete(DeleteBehavior.Cascade);
}

internal sealed class BranchHoursConfiguration : IEntityTypeConfiguration<BranchHours>
{
    public void Configure(EntityTypeBuilder<BranchHours> builder)
    {
        builder.ToTable("branch_hours", table => table.HasCheckConstraint("ck_branch_hours_clock_range", ScheduleConfiguration.ValidClockRange));
        builder.Property(hours => hours.Id).ValueGeneratedNever();
        builder.Ignore(hours => hours.Range);
        ScheduleConfiguration.BelongsToBranch(builder, hours => new { hours.ClientId, hours.BranchId });
    }
}

internal sealed class StaffHoursConfiguration : IEntityTypeConfiguration<StaffHours>
{
    public void Configure(EntityTypeBuilder<StaffHours> builder)
    {
        builder.ToTable("staff_hours", table => table.HasCheckConstraint("ck_staff_hours_clock_range", ScheduleConfiguration.ValidClockRange));
        builder.Property(hours => hours.Id).ValueGeneratedNever();
        builder.Ignore(hours => hours.Range);
        ScheduleConfiguration.BelongsToStaff(builder, hours => new { hours.ClientId, hours.StaffId });
    }
}

internal sealed class SpecialHoursConfiguration : IEntityTypeConfiguration<SpecialHours>
{
    public void Configure(EntityTypeBuilder<SpecialHours> builder)
    {
        builder.ToTable("special_hours", table => table.HasCheckConstraint("ck_special_hours_clock_range", ScheduleConfiguration.ValidClockRange));
        builder.Property(hours => hours.Id).ValueGeneratedNever();
        builder.Ignore(hours => hours.Time);
        ScheduleConfiguration.BelongsToBranch(builder, hours => new { hours.ClientId, hours.BranchId });
        builder.HasIndex(hours => new { hours.BranchId, hours.Date });
    }
}

internal sealed class BranchClosureConfiguration : IEntityTypeConfiguration<BranchClosure>
{
    public void Configure(EntityTypeBuilder<BranchClosure> builder)
    {
        builder.ToTable("branch_closures", table => table.HasCheckConstraint("ck_branch_closures_dates", "first_date <= last_date"));
        builder.Property(closure => closure.Id).ValueGeneratedNever();
        builder.Property(closure => closure.Reason).HasMaxLength(ScheduleText.MaxReasonLength);
        builder.Ignore(closure => closure.Dates);
        ScheduleConfiguration.BelongsToBranch(builder, closure => new { closure.ClientId, closure.BranchId });
        builder.HasIndex(closure => new { closure.BranchId, closure.LastDate });
    }
}

internal sealed class BranchBlockedTimeConfiguration : IEntityTypeConfiguration<BranchBlockedTime>
{
    public void Configure(EntityTypeBuilder<BranchBlockedTime> builder)
    {
        builder.ToTable("branch_blocked_times", table => table.HasCheckConstraint("ck_branch_blocked_times_range", "start_utc < end_utc"));
        builder.Property(blocked => blocked.Id).ValueGeneratedNever();
        builder.Property(blocked => blocked.Reason).HasMaxLength(ScheduleText.MaxReasonLength);
        builder.Ignore(blocked => blocked.Time);
        ScheduleConfiguration.BelongsToBranch(builder, blocked => new { blocked.ClientId, blocked.BranchId });
        builder.HasIndex(blocked => new { blocked.BranchId, blocked.EndUtc });
    }
}

internal sealed class StaffTimeOffConfiguration : IEntityTypeConfiguration<StaffTimeOff>
{
    public void Configure(EntityTypeBuilder<StaffTimeOff> builder)
    {
        builder.ToTable("staff_time_off", table => table.HasCheckConstraint("ck_staff_time_off_range", "start_utc < end_utc"));
        builder.Property(timeOff => timeOff.Id).ValueGeneratedNever();
        builder.Property(timeOff => timeOff.Reason).HasMaxLength(ScheduleText.MaxReasonLength);
        builder.Ignore(timeOff => timeOff.Time);
        ScheduleConfiguration.BelongsToStaff(builder, timeOff => new { timeOff.ClientId, timeOff.StaffId });
        builder.HasIndex(timeOff => new { timeOff.StaffId, timeOff.EndUtc });
    }
}
