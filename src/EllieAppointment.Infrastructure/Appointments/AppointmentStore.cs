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
            .Select(appointment => new { appointment.Id, appointment.StaffId, appointment.StartUtc, appointment.BlockedStartUtc, appointment.BlockedEndUtc })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new StaffBooking(row.Id, row.StaffId, row.StartUtc, new InstantRange(row.BlockedStartUtc, row.BlockedEndUtc))).ToList();
    }

    public Task<HoldOutcome> AddHoldAsync(Appointment hold, CancellationToken cancellationToken) =>
        AddAsync(hold, (_, _) => Task.CompletedTask, cancellationToken);

    public Task<HoldOutcome> AddBookedAsync(Appointment appointment, CancellationToken cancellationToken) =>
        AddAsync(
            appointment,
            async (context, token) =>
            {
                var email = Customer.NormalizeEmail(appointment.CustomerEmail);
                var customer = await context.Customers.SingleOrDefaultAsync(existing => existing.NormalizedEmail == email, token);
                if (customer is null)
                {
                    customer = new Customer(appointment.CustomerName, appointment.CustomerEmail, appointment.CustomerMobile, timeProvider.GetUtcNow());
                    context.Customers.Add(customer);
                }

                appointment.LinkCustomer(customer);
            },
            cancellationToken);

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
            .SingleOrDefaultAsync(appointment => appointment.ManageTokenHash == tokenHash || appointment.ReminderTokenHash == tokenHash, cancellationToken);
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

    public async Task<Result> ChangeTimeAsync(Guid appointmentId, Guid staffId, Func<Appointment, Result> change, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            // The staff member's turn first, then the row, in the same order as new holds, so the two cannot deadlock.
            await TakeStaffTurnAsync(context, staffId, cancellationToken);
            if (await LockAsync(context, appointmentId, cancellationToken) is not { } appointment)
            {
                return Result.Failure(IAppointmentStore.NotFound);
            }

            var result = change(appointment);
            if (!result.Succeeded)
            {
                return result;
            }

            if (appointment.StaffId != staffId)
            {
                throw new InvalidOperationException("The change must move the appointment to the staff member whose turn was taken.");
            }

            try
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateException exception) when (IsTimeTaken(exception))
            {
                return Result.Failure(IAppointmentStore.TimeTaken);
            }
            catch (DbUpdateException exception) when (attempt < 3 && IsDeadlock(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }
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

    public async Task<IReadOnlyList<Guid>> ListDueRemindersAsync(DateTimeOffset now, TimeSpan lead, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var latestStart = now + lead;
        return await context.Appointments
            .Where(appointment => appointment.Status == AppointmentStatus.Confirmed
                && appointment.ReminderSentUtc == null
                && appointment.StartUtc > now
                && appointment.StartUtc <= latestStart
                && appointment.StatusChangedUtc <= appointment.StartUtc - lead)
            .OrderBy(appointment => appointment.StartUtc)
            .Select(appointment => appointment.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListDueExpiryNoticesAsync(DateTimeOffset now, DateTimeOffset expiredSince, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Appointments
            .Where(appointment => (appointment.Status == AppointmentStatus.Unverified || appointment.Status == AppointmentStatus.Expired)
                && appointment.HoldExpiresUtc <= now
                && appointment.HoldExpiresUtc > expiredSince
                && appointment.CodeAttempts < Appointment.MaxCodeAttempts
                && appointment.ExpiryNoticeSentUtc == null
                && appointment.StartUtc > now
                && !context.Appointments.Any(newer => newer.CreatedUtc > appointment.CreatedUtc
                    && newer.CustomerEmail.ToLower() == appointment.CustomerEmail.ToLower()))
            .OrderBy(appointment => appointment.HoldExpiresUtc)
            .Select(appointment => appointment.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddInquiryAsync(Inquiry inquiry, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        context.Inquiries.Add(inquiry);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> UpdateInquiryAsync(Guid inquiryId, Func<Inquiry, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Inquiries.SingleOrDefaultAsync(inquiry => inquiry.Id == inquiryId, cancellationToken) is not { } inquiry)
        {
            return Result.Failure("That message no longer exists. Refresh the page.");
        }

        var result = change(inquiry);
        if (result.Succeeded)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Adds a new appointment in the staff member's turn. <paramref name="prepare"/> runs inside the transaction,
    /// before the insert (to link the customer, for example).
    /// </summary>
    private async Task<HoldOutcome> AddAsync(Appointment appointment, Func<AppDbContext, CancellationToken, Task> prepare, CancellationToken cancellationToken)
    {
        // A deadlock is retried: it means another writer's outcome was undecided, and the next try sees it.
        for (var attempt = 1; ; attempt++)
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            await TakeStaffTurnAsync(context, appointment.StaffId, cancellationToken);
            await prepare(context, cancellationToken);
            context.Appointments.Add(appointment);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return HoldOutcome.Held;
            }
            catch (DbUpdateException exception) when (IsTimeTaken(exception))
            {
                return HoldOutcome.SlotTaken;
            }
            catch (DbUpdateException exception) when (attempt < 3 && (IsDeadlock(exception) || IsCustomerAddedMeanwhile(exception)))
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }
    }

    /// <summary>
    /// Takes the staff member's lock (<see cref="LockStaffAsync"/>), then marks their holds whose time ran out as
    /// expired: the exclusion constraint cannot see the clock, so such a hold would still block its time.
    /// </summary>
    private async Task TakeStaffTurnAsync(AppDbContext context, Guid staffId, CancellationToken cancellationToken)
    {
        await LockStaffAsync(context, staffId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        await context.Appointments
            .Where(appointment => appointment.StaffId == staffId && appointment.Status == AppointmentStatus.Unverified && appointment.HoldExpiresUtc <= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(appointment => appointment.Status, AppointmentStatus.Expired)
                    .SetProperty(appointment => appointment.StatusChangedUtc, now),
                cancellationToken);
    }

    private static bool IsTimeTaken(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: AppointmentConfiguration.ExclusionConstraintName };

    private static bool IsDeadlock(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected };

    /// <summary>Another appointment of the same person created their customer record at the same moment.</summary>
    private static bool IsCustomerAddedMeanwhile(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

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

    /// <summary>Waits for any other change to the appointment to finish, then loads it, with its service, for changing.</summary>
    private static async Task<Appointment?> LockAsync(AppDbContext context, Guid appointmentId, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync($"SELECT 1 FROM appointments WHERE id = {appointmentId} FOR UPDATE", cancellationToken);
        return await context.Appointments.Include(appointment => appointment.Services)
            .SingleOrDefaultAsync(appointment => appointment.Id == appointmentId, cancellationToken);
    }
}
