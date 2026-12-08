using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>One client's data access (query filters and row-level security), a new context per call, nothing tracked.</summary>
internal sealed class AppointmentQueryStore(IDbContextFactory<AppDbContext> dbContextFactory) : IAppointmentQueries
{
    public async Task<IReadOnlyList<Appointment>> ListAsync(AppointmentFilter filter, CancellationToken cancellationToken)
    {
        if (filter.BranchIds.Count == 0)
        {
            return [];
        }

        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var branchIds = filter.BranchIds.ToList();
        var query = context.Appointments.AsNoTracking().Include(appointment => appointment.Services)
            .Where(appointment => branchIds.Contains(appointment.BranchId));
        if (filter.StartFrom is { } startFrom)
        {
            query = query.Where(appointment => appointment.StartUtc >= startFrom);
        }

        if (filter.StartTo is { } startTo)
        {
            query = query.Where(appointment => appointment.StartUtc < startTo);
        }

        if (filter.CreatedFrom is { } createdFrom)
        {
            query = query.Where(appointment => appointment.CreatedUtc >= createdFrom);
        }

        if (filter.CreatedTo is { } createdTo)
        {
            query = query.Where(appointment => appointment.CreatedUtc < createdTo);
        }

        if (filter.StaffId is { } staffId)
        {
            query = query.Where(appointment => appointment.StaffId == staffId);
        }

        if (filter.Statuses is { } statuses)
        {
            var wanted = statuses.ToList();
            query = query.Where(appointment => wanted.Contains(appointment.Status));
        }

        if (filter.CustomerId is { } customerId)
        {
            query = query.Where(appointment => appointment.CustomerId == customerId);
        }

        if (Pattern(filter.Search) is { } pattern)
        {
            query = query.Where(appointment =>
                EF.Functions.ILike(appointment.CustomerName, pattern, @"\")
                || EF.Functions.ILike(appointment.CustomerEmail, pattern, @"\")
                || EF.Functions.ILike(appointment.CustomerMobile, pattern, @"\"));
        }

        return await query.OrderBy(appointment => appointment.StartUtc).ThenBy(appointment => appointment.Id)
            .Take(filter.Limit)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerRow>> ListCustomersAsync(IReadOnlyCollection<Guid> branchIds, string? search, int limit, CancellationToken cancellationToken)
    {
        if (branchIds.Count == 0)
        {
            return [];
        }

        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var branches = branchIds.ToList();
        var customers = context.Customers.AsQueryable();
        if (Pattern(search) is { } pattern)
        {
            customers = customers.Where(customer =>
                EF.Functions.ILike(customer.Name, pattern, @"\")
                || EF.Functions.ILike(customer.Email, pattern, @"\")
                || EF.Functions.ILike(customer.Mobile, pattern, @"\"));
        }

        var visits = context.Appointments
            .Where(appointment => appointment.CustomerId != null && branches.Contains(appointment.BranchId))
            .GroupBy(appointment => appointment.CustomerId)
            .Select(group => new { CustomerId = group.Key, Count = group.Count(), LastStartUtc = group.Max(appointment => appointment.StartUtc) });

        return await customers
            .Join(visits, customer => (Guid?)customer.Id, visit => visit.CustomerId, (customer, visit) => new { customer, visit })
            .OrderByDescending(row => row.visit.LastStartUtc)
            .Take(limit)
            .Select(row => new CustomerRow(row.customer.Id, row.customer.Name, row.customer.Email, row.customer.Mobile, row.visit.Count, row.visit.LastStartUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<Customer?> FindCustomerAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Customers.AsNoTracking().SingleOrDefaultAsync(customer => customer.Id == customerId, cancellationToken);
    }

    public async Task<IReadOnlyList<Inquiry>> ListInquiriesAsync(IReadOnlyCollection<Guid> branchIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (branchIds.Count == 0)
        {
            return [];
        }

        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var branches = branchIds.ToList();
        return await context.Inquiries.AsNoTracking()
            .Where(inquiry => branches.Contains(inquiry.BranchId) && inquiry.CreatedUtc >= from && inquiry.CreatedUtc < to)
            .OrderByDescending(inquiry => inquiry.CreatedUtc)
            .ToListAsync(cancellationToken);
    }

    /// <summary>A case-insensitive "contains" pattern; the user's own % and _ match only themselves.</summary>
    private static string? Pattern(string? search) =>
        string.IsNullOrWhiteSpace(search)
            ? null
            : $"%{search.Trim().Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal)}%";
}
