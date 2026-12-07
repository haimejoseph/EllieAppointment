using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>
/// One client's data access, a new context per call. Changes to one appointment lock its row first
/// (<c>SELECT ... FOR UPDATE</c>), so a double click or parallel code guesses run one after the other.
/// </summary>
internal sealed class AppointmentStore(IDbContextFactory<AppDbContext> dbContextFactory, TimeProvider timeProvider) : IAppointmentStore
{
    private const string NotFound = "This request could not be found. Please choose a time again.";

    public async Task<IReadOnlyList<StaffBooking>> ListBookingsAsync(IReadOnlyCollection<Guid> staffIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (staffIds.Count == 0)
        {
            return [];
        }

        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var ids = staffIds.ToList();
        var rows = await context.Appointments.AsNoTracking()
            .Where(appointment => ids.Contains(appointment.StaffId) && appointment.BlockedStartUtc < to && appointment.BlockedEndUtc > from)
            .Where(AppointmentQueries.HoldsTimeAt(timeProvider.GetUtcNow()))
            .Select(appointment => new { appointment.StaffId, appointment.StartUtc, appointment.BlockedStartUtc, appointment.BlockedEndUtc })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new StaffBooking(row.StaffId, row.StartUtc, new InstantRange(row.BlockedStartUtc, row.BlockedEndUtc))).ToList();
    }

    public async Task<HoldOutcome> AddHoldAsync(Appointment hold, CancellationToken cancellationToken)
    {
        // A deadlock is retried: it means another writer's outcome was undecided, and the next try sees it.
        for (var attempt = 1; ; attempt++)
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            await LockStaffAsync(context, hold.StaffId, cancellationToken);
            var now = timeProvider.GetUtcNow();

            // The exclusion constraint cannot see the clock, so a hold past its time would still block the slot.
            await context.Appointments
                .Where(appointment => appointment.StaffId == hold.StaffId && appointment.Status == AppointmentStatus.Unverified && appointment.HoldExpiresUtc <= now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(appointment => appointment.Status, AppointmentStatus.Expired)
                        .SetProperty(appointment => appointment.StatusChangedUtc, now),
                    cancellationToken);

            context.Appointments.Add(hold);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return HoldOutcome.Held;
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ExclusionViolation,
                ConstraintName: AppointmentConfiguration.ExclusionConstraintName,
            })
            {
                return HoldOutcome.SlotTaken;
            }
            catch (DbUpdateException exception) when (attempt < 3 && exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }
    }

    public async Task<int> CountRequestsAsync(string email, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = Customer.NormalizeEmail(email);
        return await context.Appointments.CountAsync(
            appointment => appointment.CreatedUtc >= since && appointment.CustomerEmail.ToLower() == normalized,
            cancellationToken);
    }

    public async Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Appointments.AsNoTracking().Include(appointment => appointment.Services)
            .SingleOrDefaultAsync(appointment => appointment.Id == appointmentId, cancellationToken);
    }

    public async Task<Appointment?> FindByManageTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Appointments.AsNoTracking().Include(appointment => appointment.Services)
            .SingleOrDefaultAsync(appointment => appointment.ManageTokenHash == tokenHash, cancellationToken);
    }

    public async Task<Result> UpdateAsync(Guid appointmentId, Func<Appointment, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(context, appointmentId, cancellationToken) is not { } appointment)
        {
            return Result.Failure(NotFound);
        }

        var result = change(appointment);
        if (!result.Succeeded)
        {
            return result;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<CodeOutcome?> EnterCodeAsync(Guid appointmentId, Func<Appointment, Customer, CodeOutcome> enter, CancellationToken cancellationToken)
    {
        // A second try only when another appointment of the same person created their customer record meanwhile.
        for (var attempt = 1; ; attempt++)
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            if (await LockAsync(context, appointmentId, cancellationToken) is not { } appointment)
            {
                return null;
            }

            var email = Customer.NormalizeEmail(appointment.CustomerEmail);
            var existing = await context.Customers.SingleOrDefaultAsync(customer => customer.NormalizedEmail == email, cancellationToken);
            var customer = existing ?? new Customer(appointment.CustomerName, appointment.CustomerEmail, appointment.CustomerMobile, timeProvider.GetUtcNow());

            var outcome = enter(appointment, customer);
            if (outcome == CodeOutcome.Confirmed && existing is null)
            {
                context.Customers.Add(customer);
            }

            try
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return outcome;
            }
            catch (DbUpdateException exception) when (attempt == 1 && exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }
    }

    public async Task AddInquiryAsync(Inquiry inquiry, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        context.Inquiries.Add(inquiry);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Makes writers of one staff member's appointments take turns until their transactions end. Without it, two
    /// transactions inserting overlapping times can each wait for the other inside the exclusion check, which
    /// PostgreSQL ends after a second by failing one with a deadlock instead of a clear "taken". Any code that adds
    /// or moves appointments must take this lock first.
    /// </summary>
    internal static async Task LockStaffAsync(AppDbContext context, Guid staffId, CancellationToken cancellationToken)
    {
        var bytes = staffId.ToByteArray();
        var key = BitConverter.ToInt64(bytes, 0) ^ BitConverter.ToInt64(bytes, 8);
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
    }

    /// <summary>Waits for any other change to the appointment to finish, then loads it for changing.</summary>
    private static async Task<Appointment?> LockAsync(AppDbContext context, Guid appointmentId, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync($"SELECT 1 FROM appointments WHERE id = {appointmentId} FOR UPDATE", cancellationToken);
        return await context.Appointments.SingleOrDefaultAsync(appointment => appointment.Id == appointmentId, cancellationToken);
    }
}
