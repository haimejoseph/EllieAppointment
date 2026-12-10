using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>One customer's data in the current client, through the client's own data access.</summary>
internal sealed class CustomerDataStore(IDbContextFactory<AppDbContext> dbContextFactory) : ICustomerDataStore
{
    public async Task<CustomerData?> LoadAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        return await LoadAsync(context, customerId, cancellationToken);
    }

    public async Task<Result?> EraseAsync(Guid customerId, Func<CustomerData, Result> erase, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Holds the record, so a change to it at the same moment (a code entered) waits for the erasure.
        await context.Database.ExecuteSqlAsync($"SELECT 1 FROM customers WHERE id = {customerId} FOR UPDATE", cancellationToken);
        if (await LoadAsync(context, customerId, cancellationToken) is not { } data)
        {
            return null;
        }

        var outcome = erase(data);
        if (!outcome.Succeeded)
        {
            return outcome;
        }

        context.Inquiries.RemoveRange(data.Inquiries);
        await context.SaveChangesAsync(cancellationToken);

        // After the appointments no longer point at it.
        context.Customers.Remove(data.Customer);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }

    private static async Task<CustomerData?> LoadAsync(AppDbContext context, Guid customerId, CancellationToken cancellationToken)
    {
        if (await context.Customers.SingleOrDefaultAsync(customer => customer.Id == customerId, cancellationToken) is not { } customer)
        {
            return null;
        }

        var email = customer.NormalizedEmail;
        var appointments = await context.Appointments
            .Include(appointment => appointment.Services)
            .Where(appointment => appointment.CustomerId == customerId || appointment.CustomerEmail.ToLower() == email)
            .OrderBy(appointment => appointment.StartUtc)
            .ToListAsync(cancellationToken);
        var inquiries = await context.Inquiries
            .Where(inquiry => inquiry.Email.ToLower() == email)
            .OrderBy(inquiry => inquiry.CreatedUtc)
            .ToListAsync(cancellationToken);
        return new CustomerData(customer, appointments, inquiries);
    }
}
