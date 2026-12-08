using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <summary>An appointment as the admin screens show it, on the client's clock.</summary>
/// <param name="Id">The appointment.</param>
/// <param name="BranchId">Its branch.</param>
/// <param name="BranchName">The branch's name.</param>
/// <param name="StaffId">Its staff member.</param>
/// <param name="StaffName">Their name.</param>
/// <param name="ServiceId">The service booked.</param>
/// <param name="ServiceName">Its name when booked.</param>
/// <param name="DurationMinutes">Its length when booked.</param>
/// <param name="Price">"PHP 350", or null.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="CancelledBy">Who cancelled it, when cancelled.</param>
/// <param name="LocalStart">The start.</param>
/// <param name="LocalEnd">The end, buffers not included.</param>
/// <param name="LocalCreated">When it was made or requested.</param>
/// <param name="CustomerId">The customer record, once the email is proven.</param>
/// <param name="CustomerName">As typed for this appointment.</param>
/// <param name="CustomerEmail">As typed.</param>
/// <param name="CustomerMobile">As typed.</param>
/// <param name="Notes">The customer's notes, plain text.</param>
/// <param name="HoldsTime">Whether it takes the staff member's time now (confirmed, done, or a hold still waiting for its code).</param>
/// <param name="HasStarted">Whether it can be marked completed or missed.</param>
/// <param name="FollowUp">The business's follow-up note.</param>
public sealed record AppointmentView(
    Guid Id,
    Guid BranchId,
    string BranchName,
    Guid StaffId,
    string StaffName,
    Guid ServiceId,
    string ServiceName,
    int DurationMinutes,
    string? Price,
    AppointmentStatus Status,
    CancelledBy? CancelledBy,
    DateTime LocalStart,
    DateTime LocalEnd,
    DateTime LocalCreated,
    Guid? CustomerId,
    string CustomerName,
    string CustomerEmail,
    string CustomerMobile,
    string? Notes,
    bool HoldsTime,
    bool HasStarted,
    FollowUp FollowUp)
{
    public bool IsConfirmed => Status == AppointmentStatus.Confirmed;

    /// <summary>"Confirmed", "Waiting for code", "Cancelled by the customer", ...</summary>
    public string StatusText => AdminAppointmentViews.StatusText(Status, CancelledBy, HoldsTime);
}

internal static class AdminAppointmentViews
{
    public static AppointmentView View(Appointment appointment, LoadedCatalog loaded, DateTimeOffset now)
    {
        var zone = LocalTimes.Zone(loaded.TimeZone);
        var line = appointment.Services[0];
        return new AppointmentView(
            appointment.Id,
            appointment.BranchId,
            loaded.Catalog.Branches.SingleOrDefault(branch => branch.Id == appointment.BranchId)?.Name ?? "",
            appointment.StaffId,
            loaded.Catalog.FindStaff(appointment.StaffId)?.Name ?? "",
            line.ServiceId,
            line.ServiceName,
            line.DurationMinutes,
            line.Price is { } price ? AppointmentText.Price(price, loaded.Currency) : null,
            appointment.Status,
            appointment.CancelledBy,
            LocalTimes.ToLocal(zone, appointment.StartUtc),
            LocalTimes.ToLocal(zone, appointment.EndUtc),
            LocalTimes.ToLocal(zone, appointment.CreatedUtc),
            appointment.CustomerId,
            appointment.CustomerName,
            appointment.CustomerEmail,
            appointment.CustomerMobile,
            appointment.Notes,
            appointment.HoldsTime(now),
            appointment.StartUtc <= now,
            appointment.FollowUp);
    }

    public static string StatusText(AppointmentStatus status, CancelledBy? cancelledBy, bool holdsTime) => status switch
    {
        AppointmentStatus.Unverified when holdsTime => "Waiting for code",
        AppointmentStatus.Unverified or AppointmentStatus.Expired => "Not verified",
        AppointmentStatus.Confirmed => "Confirmed",
        AppointmentStatus.Cancelled when cancelledBy == CancelledBy.Customer => "Cancelled by the customer",
        AppointmentStatus.Cancelled => "Cancelled by the business",
        AppointmentStatus.Completed => "Completed",
        AppointmentStatus.NoShow => "No-show",
        _ => status.ToString(),
    };
}
