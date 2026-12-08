using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// Reads of the current client's appointments, customers, and inquiries for the admin screens, through the client's
/// own data access. Row-level security separates clients, not branches: callers pass the branches the signed-in
/// admin may see, and nothing outside them is returned.
/// </summary>
public interface IAppointmentQueries
{
    /// <returns>Read-only copies with their services, soonest start first, at most <see cref="AppointmentFilter.Limit"/>.</returns>
    Task<IReadOnlyList<Appointment>> ListAsync(AppointmentFilter filter, CancellationToken cancellationToken);

    /// <summary>Customers with at least one appointment at the given branches, counting only those appointments.</summary>
    /// <param name="branchIds">The branches the admin may see.</param>
    /// <param name="search">Part of a name, email, or mobile number, or null for everyone.</param>
    /// <param name="limit">The most rows returned, newest appointment first.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<CustomerRow>> ListCustomersAsync(IReadOnlyCollection<Guid> branchIds, string? search, int limit, CancellationToken cancellationToken);

    /// <returns>A read-only copy, or null.</returns>
    Task<Customer?> FindCustomerAsync(Guid customerId, CancellationToken cancellationToken);

    /// <returns>Read-only copies received between <paramref name="from"/> and <paramref name="to"/>, newest first.</returns>
    Task<IReadOnlyList<Inquiry>> ListInquiriesAsync(IReadOnlyCollection<Guid> branchIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

/// <param name="BranchIds">Only these branches; an empty list finds nothing.</param>
/// <param name="StartFrom">Appointments starting at or after this.</param>
/// <param name="StartTo">Appointments starting before this.</param>
/// <param name="CreatedFrom">Made (or requested) at or after this.</param>
/// <param name="CreatedTo">Made before this.</param>
/// <param name="StaffId">One staff member's.</param>
/// <param name="Statuses">Only these statuses; null for every status.</param>
/// <param name="CustomerId">One customer's.</param>
/// <param name="Search">Part of the customer's name, email, or mobile number.</param>
/// <param name="Limit">The most rows returned.</param>
public sealed record AppointmentFilter(
    IReadOnlyCollection<Guid> BranchIds,
    DateTimeOffset? StartFrom = null,
    DateTimeOffset? StartTo = null,
    DateTimeOffset? CreatedFrom = null,
    DateTimeOffset? CreatedTo = null,
    Guid? StaffId = null,
    IReadOnlyCollection<AppointmentStatus>? Statuses = null,
    Guid? CustomerId = null,
    string? Search = null,
    int Limit = 1000);

/// <param name="Id">The customer.</param>
/// <param name="Name">Their newest name.</param>
/// <param name="Email">Their email address.</param>
/// <param name="Mobile">Their newest mobile number.</param>
/// <param name="Appointments">Their appointments at the branches asked about.</param>
/// <param name="LastStartUtc">The start of the latest of those.</param>
public sealed record CustomerRow(Guid Id, string Name, string Email, string Mobile, int Appointments, DateTimeOffset LastStartUtc);
