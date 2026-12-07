using EllieAppointment.Application.Email;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// The emails of the appointment flow. Everything a customer typed goes through <see cref="EmailContent"/>, which
/// HTML-encodes it. Replies to customer emails go to the branch (or nowhere when it has no email); replies to alerts
/// go to the customer.
/// </summary>
internal static class AppointmentEmails
{
    public static EmailMessage Code(AppointmentSummary appointment, string code, int holdMinutes) =>
        new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"Your code to confirm your appointment with {appointment.BusinessName} is:")
            .Paragraph(code)
            .Paragraph(Details(appointment))
            .Paragraph($"Enter the code on the appointment page within {holdMinutes} minutes; until then we keep the time for you. "
                + "If you did not ask for this, you can ignore this email: nothing is booked without the code.")
            .ToMessage(appointment.CustomerEmail, $"{code} is your code for {appointment.BusinessName}", appointment.BranchEmail);

    public static EmailMessage Confirmation(AppointmentSummary appointment, Uri manageLink) =>
        new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"Your appointment with {appointment.BusinessName} is confirmed.")
            .Paragraph(Details(appointment))
            .Paragraph(Contact(appointment))
            .Link("See your appointment", manageLink)
            .Paragraph("Keep this email: the link is private to you.")
            .ToMessage(appointment.CustomerEmail, $"Confirmed: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.BranchEmail);

    public static EmailMessage NewAppointmentAlert(AppointmentSummary appointment, string recipient) =>
        new EmailContent()
            .Paragraph($"A customer made an appointment online at {appointment.BranchName}.")
            .Paragraph(Details(appointment))
            .Paragraph(string.Join("\n",
            [
                $"Customer: {appointment.CustomerName}",
                $"Email: {appointment.CustomerEmail}",
                $"Mobile: {appointment.CustomerMobile}",
                .. appointment.Notes is { } notes ? [$"Notes: {notes}"] : Array.Empty<string>(),
            ]))
            .ToMessage(recipient, $"New appointment: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.CustomerEmail);

    private static string Details(AppointmentSummary appointment) => string.Join("\n",
    [
        $"{appointment.ServiceName} ({AppointmentText.Duration(appointment.DurationMinutes)})",
        AppointmentText.When(appointment.LocalStart),
        $"With {appointment.StaffName}",
        $"At {appointment.BranchName}{(appointment.BranchAddress is { } address ? $", {address}" : "")}",
        .. appointment.Price is { } price ? [$"Price: {price}"] : Array.Empty<string>(),
    ]);

    private static string Contact(AppointmentSummary appointment) =>
        (appointment.BranchPhone, appointment.BranchEmail) switch
        {
            ({ } phone, { } email) => $"To change or cancel it, call {phone} or email {email}.",
            ({ } phone, null) => $"To change or cancel it, call {phone}.",
            (null, { } email) => $"To change or cancel it, email {email}.",
            _ => "To change or cancel it, please contact us.",
        };
}
