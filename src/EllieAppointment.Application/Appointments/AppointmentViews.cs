using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Appointments;

/// <param name="BranchId">The branch chosen.</param>
/// <param name="ServiceId">The service chosen.</param>
/// <param name="StaffId">The staff member chosen, or null for "Any available".</param>
/// <param name="Start">The start time chosen.</param>
/// <param name="Name">The customer's name.</param>
/// <param name="Email">Where the code goes.</param>
/// <param name="Mobile">Required, never checked by SMS.</param>
/// <param name="Notes">Optional notes for the business.</param>
/// <param name="AcceptedPrivacyNotice">Whether they ticked the privacy notice.</param>
/// <param name="Honeypot">A hidden field that must stay empty.</param>
public sealed record AppointmentRequest(
    Guid BranchId,
    Guid ServiceId,
    Guid? StaffId,
    DateTimeOffset Start,
    string? Name,
    string? Email,
    string? Mobile,
    string? Notes,
    bool AcceptedPrivacyNotice,
    string? Honeypot);

/// <param name="AppointmentId">The held request, for the code page.</param>
/// <param name="CodeSent">False when the email provider refused the code; the customer can ask for it again.</param>
public sealed record HeldRequest(Guid AppointmentId, bool CodeSent);

/// <param name="ManageToken">The private link's token; the page goes there next.</param>
/// <param name="ConfirmationSent">False when the confirmation email could not be sent.</param>
public sealed record ConfirmedRequest(string ManageToken, bool ConfirmationSent);

/// <summary>What the code page may show to whoever has the request's address: nothing that identifies the customer.</summary>
public sealed record PendingRequest(
    Guid Id,
    AppointmentStatus Status,
    string ServiceName,
    string StaffName,
    string BranchName,
    string BranchSlug,
    DateTime LocalStart,
    string MaskedEmail,
    DateTime? LocalHoldExpires,
    bool IsHolding);

/// <summary>An appointment as its private link shows it.</summary>
public sealed record AppointmentSummary(
    Guid Id,
    AppointmentStatus Status,
    string BusinessName,
    string BranchName,
    string BranchSlug,
    string? BranchAddress,
    string? BranchPhone,
    string? BranchEmail,
    string StaffName,
    string ServiceName,
    int DurationMinutes,
    string? Price,
    DateTime LocalStart,
    DateTime LocalEnd,
    string CustomerName,
    string CustomerEmail,
    string CustomerMobile,
    string? Notes);
