using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// The current client's appointments, customers, and inquiries, through the client's own data access (query
/// filters and row-level security). The database's double-booking guard is the last word on whether a time is
/// free: <see cref="AddHoldAsync"/> reports when it refuses a hold.
/// </summary>
public interface IAppointmentStore
{
    /// <summary>
    /// The time each of <paramref name="staffIds"/> is taken between <paramref name="from"/> and <paramref name="to"/>:
    /// appointments that keep their time, including holds that have not expired, each with its buffers.
    /// </summary>
    Task<IReadOnlyList<StaffBooking>> ListBookingsAsync(IReadOnlyCollection<Guid> staffIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Marks the client's expired holds <see cref="AppointmentStatus.Expired"/>, then saves the new hold.</summary>
    Task<HoldOutcome> AddHoldAsync(Appointment hold, CancellationToken cancellationToken);

    /// <summary>Requests (held appointments) made with this email address since <paramref name="since"/>, whatever their letter case.</summary>
    Task<int> CountRequestsAsync(string email, DateTimeOffset since, CancellationToken cancellationToken);

    /// <returns>A read-only copy with its services, or null.</returns>
    Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken);

    /// <returns>The appointment whose private link has this token hash, or null.</returns>
    Task<Appointment?> FindByManageTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the appointment, applies <paramref name="change"/>, and saves only if it succeeded, so two requests
    /// for the same appointment never interleave.
    /// </summary>
    Task<Result> UpdateAsync(Guid appointmentId, Func<Appointment, Result> change, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the appointment and hands <paramref name="enter"/> the customer with its email address: the existing
    /// record, or a new one that is saved only when the code confirms the appointment. Wrong codes are saved too,
    /// and parallel guesses wait for each other, so the attempt limit holds.
    /// </summary>
    /// <returns>The outcome, or null when there is no such appointment.</returns>
    Task<CodeOutcome?> EnterCodeAsync(Guid appointmentId, Func<Appointment, Customer, CodeOutcome> enter, CancellationToken cancellationToken);

    Task AddInquiryAsync(Inquiry inquiry, CancellationToken cancellationToken);
}

/// <param name="StaffId">Who.</param>
/// <param name="StartUtc">When the appointment starts, for counting each person's appointments on a date.</param>
/// <param name="BlockedTime">The time taken, buffers included.</param>
public sealed record StaffBooking(Guid StaffId, DateTimeOffset StartUtc, InstantRange BlockedTime);

public enum HoldOutcome
{
    Held,

    /// <summary>The database refused it: the staff member's time overlaps another appointment that keeps its time.</summary>
    SlotTaken,
}
