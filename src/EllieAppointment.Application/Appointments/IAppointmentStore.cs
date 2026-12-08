using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// The current client's appointments, customers, and inquiries, through the client's own data access (query
/// filters and row-level security). The database's double-booking guard is the last word on whether a time is
/// free: <see cref="AddHoldAsync"/>, <see cref="AddBookedAsync"/>, and <see cref="ChangeTimeAsync"/> report when it
/// refuses one. Every write that adds or moves an appointment goes through those three.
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

    /// <summary>
    /// Saves an appointment the business entered (<see cref="Appointment.Book"/>), linked to the customer with its
    /// email address: the existing record, updated to the newest name and mobile, or a new one.
    /// </summary>
    Task<HoldOutcome> AddBookedAsync(Appointment appointment, CancellationToken cancellationToken);

    /// <summary>Requests (held appointments) made with this email address since <paramref name="since"/>, whatever their letter case.</summary>
    Task<int> CountRequestsAsync(string email, DateTimeOffset since, CancellationToken cancellationToken);

    /// <returns>A read-only copy with its services, or null.</returns>
    Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken);

    /// <returns>The appointment whose private link (from the confirmation or the reminder) has this token hash, or null.</returns>
    Task<Appointment?> FindByManageTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the appointment, applies <paramref name="change"/>, and saves only if it succeeded, so two requests
    /// for the same appointment never interleave. Not for changes of time or staff: use <see cref="ChangeTimeAsync"/>.
    /// </summary>
    Task<Result> UpdateAsync(Guid appointmentId, Func<Appointment, Result> change, CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="UpdateAsync"/>, for a change that moves the appointment to a time of <paramref name="staffId"/>
    /// (its own staff member, or the one it is reassigned to): first takes that person's turn, as new holds do, so a
    /// lost race is <see cref="TimeTaken"/> rather than an error.
    /// </summary>
    Task<Result> ChangeTimeAsync(Guid appointmentId, Guid staffId, Func<Appointment, Result> change, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the appointment and hands <paramref name="enter"/> the customer with its email address: the existing
    /// record, or a new one that is saved only when the code confirms the appointment. Wrong codes are saved too,
    /// and parallel guesses wait for each other, so the attempt limit holds.
    /// </summary>
    /// <returns>The outcome, or null when there is no such appointment.</returns>
    Task<CodeOutcome?> EnterCodeAsync(Guid appointmentId, Func<Appointment, Customer, CodeOutcome> enter, CancellationToken cancellationToken);

    Task AddInquiryAsync(Inquiry inquiry, CancellationToken cancellationToken);

    /// <summary>Confirmed appointments that may need a reminder (<see cref="Appointment.NeedsReminder"/>).</summary>
    Task<IReadOnlyList<Guid>> ListDueRemindersAsync(DateTimeOffset now, TimeSpan lead, CancellationToken cancellationToken);

    /// <summary>
    /// Requests whose hold ran out after <paramref name="expiredSince"/> and that may need a notice
    /// (<see cref="Appointment.NeedsExpiryNotice"/>), leaving out any followed by a newer request with the same
    /// email address, so a person who tried again hears nothing about the first try.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListDueExpiryNoticesAsync(DateTimeOffset now, DateTimeOffset expiredSince, CancellationToken cancellationToken);

    /// <summary>Applies <paramref name="change"/> to the inquiry and saves only if it succeeded.</summary>
    Task<Result> UpdateInquiryAsync(Guid inquiryId, Func<Inquiry, Result> change, CancellationToken cancellationToken);

    /// <summary>When the database refused a new time because the staff member's time is taken.</summary>
    public const string TimeTaken = "Sorry, that time was just taken. Please choose another time.";

    public const string NotFound = "That appointment no longer exists. Refresh the page.";
}

/// <param name="AppointmentId">The appointment, so a change of time can leave its own time out.</param>
/// <param name="StaffId">Who.</param>
/// <param name="StartUtc">When the appointment starts, for counting each person's appointments on a date.</param>
/// <param name="BlockedTime">The time taken, buffers included.</param>
public sealed record StaffBooking(Guid AppointmentId, Guid StaffId, DateTimeOffset StartUtc, InstantRange BlockedTime);

public enum HoldOutcome
{
    Held,

    /// <summary>The database refused it: the staff member's time overlaps another appointment that keeps its time.</summary>
    SlotTaken,
}
