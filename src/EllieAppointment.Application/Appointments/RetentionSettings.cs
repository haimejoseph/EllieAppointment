namespace EllieAppointment.Application.Appointments;

/// <param name="UnfinishedRequestMonths">
/// How long requests that never became an appointment (codes never entered) and inquiries (taken times and contact
/// messages) are kept for follow-up before they are deleted. The privacy notice tells customers this period.
/// </param>
public sealed record RetentionSettings(int UnfinishedRequestMonths = 12);
