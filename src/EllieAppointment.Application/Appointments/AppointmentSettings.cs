namespace EllieAppointment.Application.Appointments;

/// <param name="HoldMinutes">How long an unverified request keeps its time while the customer enters the code.</param>
/// <param name="MaxRequestsPerEmailPerHour">
/// Requests (each sending a code) for one email address in an hour before more are refused, so nobody can flood
/// someone else's inbox. Each request can send at most <c>Appointment.MaxCodesSent</c> codes.
/// </param>
public sealed record AppointmentSettings(int HoldMinutes = 10, int MaxRequestsPerEmailPerHour = 5);
