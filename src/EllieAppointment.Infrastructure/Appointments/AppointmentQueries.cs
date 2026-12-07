using System.Linq.Expressions;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>Appointment conditions shared by the stores, written so EF Core turns them into SQL.</summary>
internal static class AppointmentQueries
{
    /// <summary>Same rule as <see cref="Appointment.HoldsTime"/>.</summary>
    public static Expression<Func<Appointment, bool>> HoldsTimeAt(DateTimeOffset now) =>
        appointment => appointment.Status == AppointmentStatus.Confirmed
            || appointment.Status == AppointmentStatus.Completed
            || appointment.Status == AppointmentStatus.NoShow
            || (appointment.Status == AppointmentStatus.Unverified && appointment.HoldExpiresUtc > now);

    /// <summary>Confirmed appointments, and holds still waiting for their code, that have not ended.</summary>
    public static Expression<Func<Appointment, bool>> UpcomingAt(DateTimeOffset now) =>
        appointment => appointment.EndUtc > now
            && (appointment.Status == AppointmentStatus.Confirmed
                || (appointment.Status == AppointmentStatus.Unverified && appointment.HoldExpiresUtc > now));

    public static async Task<IReadOnlyDictionary<Guid, int>> UpcomingByStaffAsync(AppDbContext context, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Appointments
            .Where(UpcomingAt(now))
            .GroupBy(appointment => appointment.StaffId)
            .Select(group => new { StaffId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.StaffId, row => row.Count, cancellationToken);

    public static async Task<IReadOnlyDictionary<Guid, int>> UpcomingByBranchAsync(AppDbContext context, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Appointments
            .Where(UpcomingAt(now))
            .GroupBy(appointment => appointment.BranchId)
            .Select(group => new { BranchId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.BranchId, row => row.Count, cancellationToken);
}
