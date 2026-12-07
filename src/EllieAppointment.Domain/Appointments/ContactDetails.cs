namespace EllieAppointment.Domain.Appointments;

/// <summary>What a customer or visitor typed in, already validated by the caller.</summary>
/// <param name="Name">Their name.</param>
/// <param name="Email">A single plain address.</param>
/// <param name="Mobile">Their mobile number, as typed.</param>
/// <param name="Notes">Optional notes or a message.</param>
public sealed record ContactDetails(string Name, string Email, string Mobile, string? Notes)
{
    internal void EnsureValid()
    {
        if (!Customer.IsValidName(Name))
        {
            throw new ArgumentException($"A name is required, up to {Customer.MaxNameLength} characters.", nameof(Name));
        }

        Customer.EnsureEmail(Email);
        if (!Customer.IsValidMobile(Mobile))
        {
            throw new ArgumentException("A valid mobile number is required.", nameof(Mobile));
        }

        if (Notes is { } notes && notes.Trim().Length > Appointment.MaxNotesLength)
        {
            throw new ArgumentException($"Notes are up to {Appointment.MaxNotesLength} characters.", nameof(Notes));
        }
    }

    internal static string? CleanNotes(string? notes) => string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
}
