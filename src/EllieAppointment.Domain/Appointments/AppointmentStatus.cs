namespace EllieAppointment.Domain.Appointments;

public enum AppointmentStatus
{
    /// <summary>Waiting for the code emailed to the customer; keeps the time until <see cref="Appointment.HoldExpiresUtc"/>.</summary>
    Unverified,

    Confirmed,

    Cancelled,

    /// <summary>The code was not entered in time, or was wrong too often; the time is free again.</summary>
    Expired,

    Completed,

    NoShow,
}
