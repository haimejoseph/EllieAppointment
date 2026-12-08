using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <param name="Id">The customer.</param>
/// <param name="Name">Their newest name.</param>
/// <param name="Email">Their email address.</param>
/// <param name="Mobile">Their newest mobile number.</param>
/// <param name="Appointments">How many appointments they have at the branches the admin may see.</param>
/// <param name="LastLocalStart">The start of the latest of those, on the client's clock.</param>
public sealed record CustomerSummary(Guid Id, string Name, string Email, string Mobile, int Appointments, DateTime LastLocalStart);

/// <param name="Customers">Latest appointment first.</param>
/// <param name="IsTruncated">More matched than are shown; search to narrow them.</param>
public sealed record CustomerList(IReadOnlyList<CustomerSummary> Customers, bool IsTruncated);

/// <param name="Id">The customer.</param>
/// <param name="Name">Their newest name.</param>
/// <param name="Email">Their email address.</param>
/// <param name="Mobile">Their newest mobile number.</param>
/// <param name="Appointments">Their appointments at the branches the admin may see, latest first.</param>
public sealed record CustomerHistory(Guid Id, string Name, string Email, string Mobile, IReadOnlyList<AppointmentView> Appointments);

/// <summary>
/// The customers who have made appointments (their email proven, or added by the business), with their history.
/// A branch manager sees only customers with appointments at their branches, and only those appointments.
/// </summary>
public sealed class CustomersHandler(IAppointmentQueries queries, ICatalogStore catalogStore, BranchAccess access, TimeProvider timeProvider)
{
    public const int ListLimit = 200;
    public const int HistoryLimit = 500;

    public async Task<CustomerList> ListAsync(string? search, CancellationToken cancellationToken)
    {
        var branchIds = await AllowedBranchesAsync(cancellationToken);
        if (branchIds.Count == 0 || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return new CustomerList([], false);
        }

        var zone = LocalTimes.Zone(loaded.TimeZone);
        var rows = await queries.ListCustomersAsync(branchIds, search, ListLimit + 1, cancellationToken);
        return new CustomerList(
            rows.Take(ListLimit)
                .Select(row => new CustomerSummary(row.Id, row.Name, row.Email, row.Mobile, row.Appointments, LocalTimes.ToLocal(zone, row.LastStartUtc)))
                .ToList(),
            rows.Count > ListLimit);
    }

    /// <returns>The customer and their history, or null when they have no appointment at a branch the admin may see.</returns>
    public async Task<CustomerHistory?> HistoryAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var branchIds = await AllowedBranchesAsync(cancellationToken);
        if (branchIds.Count == 0
            || await queries.FindCustomerAsync(customerId, cancellationToken) is not { } customer
            || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return null;
        }

        var appointments = await queries.ListAsync(new AppointmentFilter(branchIds, CustomerId: customerId, Limit: HistoryLimit), cancellationToken);
        if (appointments.Count == 0)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        return new CustomerHistory(
            customer.Id,
            customer.Name,
            customer.Email,
            customer.Mobile,
            appointments.OrderByDescending(appointment => appointment.StartUtc).Select(appointment => AdminAppointmentViews.View(appointment, loaded, now)).ToList());
    }

    private async Task<IReadOnlyCollection<Guid>> AllowedBranchesAsync(CancellationToken cancellationToken) =>
        (await access.VisibleBranchesAsync(cancellationToken)).Select(branch => branch.Id).ToList();
}
