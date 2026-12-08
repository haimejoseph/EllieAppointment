namespace EllieAppointment.Domain.Appointments;

public enum InquiryKind
{
    /// <summary>Someone filled in the appointment details, but the time was taken before it could be held.</summary>
    AppointmentRequest,

    /// <summary>A message from the home page's contact form.</summary>
    ContactMessage,
}

/// <summary>
/// Contact details someone left without a finished appointment, kept for the follow-up list. A request
/// that was held but never verified is not an inquiry: the unverified or expired appointment itself is the record.
/// Submitted only after the person agreed to the privacy notice, so the creation time is also the consent time.
/// </summary>
public sealed class Inquiry : ClientOwnedEntity
{
    public const int MaxMessageLength = 2000;

    private Inquiry()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public InquiryKind Kind { get; private set; }

    public string Name { get; private set; } = null!;

    public string Email { get; private set; } = null!;

    /// <summary>Required for appointment requests, optional on the contact form.</summary>
    public string? Mobile { get; private set; }

    /// <summary>The contact form's message, or the notes of an appointment request. Plain text.</summary>
    public string? Message { get; private set; }

    public Guid? ServiceId { get; private set; }

    /// <summary>Null when they chose "Any available".</summary>
    public Guid? StaffId { get; private set; }

    public DateTimeOffset? RequestedStartUtc { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>The business's notes after contacting the person.</summary>
    public FollowUp FollowUp { get; private set; } = FollowUp.None;

    public static Inquiry ForAppointmentRequest(Guid branchId, Guid serviceId, Guid? staffId, DateTimeOffset requestedStart, ContactDetails contact, DateTimeOffset now)
    {
        contact.EnsureValid();
        return new Inquiry
        {
            Id = Guid.CreateVersion7(now),
            BranchId = branchId,
            Kind = InquiryKind.AppointmentRequest,
            Name = contact.Name.Trim(),
            Email = contact.Email.Trim(),
            Mobile = contact.Mobile.Trim(),
            Message = ContactDetails.CleanNotes(contact.Notes),
            ServiceId = serviceId,
            StaffId = staffId,
            RequestedStartUtc = requestedStart.ToUniversalTime(),
            CreatedUtc = now.ToUniversalTime(),
        };
    }

    public static Inquiry ForMessage(Guid branchId, string name, string email, string? mobile, string message, DateTimeOffset now)
    {
        if (!Customer.IsValidName(name))
        {
            throw new ArgumentException($"A name is required, up to {Customer.MaxNameLength} characters.", nameof(name));
        }

        if (!IsValidMessage(message))
        {
            throw new ArgumentException($"A message is required, up to {MaxMessageLength} characters.", nameof(message));
        }

        if (!string.IsNullOrWhiteSpace(mobile) && !Customer.IsValidMobile(mobile))
        {
            throw new ArgumentException("The mobile number is not valid.", nameof(mobile));
        }

        return new Inquiry
        {
            Id = Guid.CreateVersion7(now),
            BranchId = branchId,
            Kind = InquiryKind.ContactMessage,
            Name = name.Trim(),
            Email = Customer.EnsureEmail(email),
            Mobile = string.IsNullOrWhiteSpace(mobile) ? null : mobile.Trim(),
            Message = message.Trim(),
            CreatedUtc = now.ToUniversalTime(),
        };
    }

    public void RecordFollowUp(FollowUp followUp) => FollowUp = followUp;

    public static bool IsValidMessage(string? message) => !string.IsNullOrWhiteSpace(message) && message.Trim().Length <= MaxMessageLength;
}
