using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>Deletes old unfinished requests of every client through system access (no current client in a job).</summary>
public sealed class RetentionStore(ISystemDbContextFactory contextFactory) : IRetentionStore
{
    public async Task<PurgedRequests> PurgeUnfinishedAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Their service lines go with them (cascade in the database).
        var appointments = await context.Appointments
            .Where(appointment => (appointment.Status == AppointmentStatus.Unverified || appointment.Status == AppointmentStatus.Expired)
                && appointment.CreatedUtc < createdBefore)
            .ExecuteDeleteAsync(cancellationToken);
        var inquiries = await context.Inquiries.Where(inquiry => inquiry.CreatedUtc < createdBefore).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new PurgedRequests(appointments, inquiries);
    }
}
