using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// Everything the current client holds about one customer: their record, the appointments linked to it or made with
/// the same email address (in any letter case, including requests never confirmed), and inquiries from that address.
/// </summary>
/// <param name="Customer">Their record.</param>
/// <param name="Appointments">With their services, oldest first.</param>
/// <param name="Inquiries">Oldest first.</param>
public sealed record CustomerData(Customer Customer, IReadOnlyList<Appointment> Appointments, IReadOnlyList<Inquiry> Inquiries);

/// <summary>A customer's data for access and erasure requests, through the client's own data access.</summary>
public interface ICustomerDataStore
{
    /// <returns>Read-only copies, or null when there is no such customer.</returns>
    Task<CustomerData?> LoadAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>
    /// In one transaction: loads the customer's data for changing and hands it to <paramref name="erase"/>, which
    /// erases the details on each appointment. Only if it succeeded, saves the appointments and deletes the inquiries
    /// and the customer record.
    /// </summary>
    /// <returns>The outcome, or null when there is no such customer.</returns>
    Task<Result?> EraseAsync(Guid customerId, Func<CustomerData, Result> erase, CancellationToken cancellationToken);
}
