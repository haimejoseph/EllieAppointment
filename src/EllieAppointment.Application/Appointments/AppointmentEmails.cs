using EllieAppointment.Application.Email;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// The emails of the appointment flow. Everything a customer typed goes through <see cref="EmailContent"/>, which
/// HTML-encodes it. Customer emails show the business's name as the sender, and replies go to the branch (or nowhere
/// when it has no email); alerts come from the product, and replies go to the customer.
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
            .ToMessage(appointment.CustomerEmail, $"{code} is your code for {appointment.BusinessName}", appointment.BranchEmail, appointment.BusinessName);

    /// <param name="appointment">The confirmed appointment.</param>
    /// <param name="manageLink">The private link; null when the site's address is not known (no link is sent then).</param>
    public static EmailMessage Confirmation(AppointmentSummary appointment, Uri? manageLink)
    {
        var content = new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"Your appointment with {appointment.BusinessName} is confirmed.")
            .Paragraph(Details(appointment))
            .Paragraph(Contact(appointment));
        if (manageLink is not null)
        {
            content.Link("See, change, or cancel your appointment", manageLink)
                .Paragraph("Keep this email: the link is private to you.");
        }

        return content.ToMessage(appointment.CustomerEmail, $"Confirmed: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.BranchEmail, appointment.BusinessName);
    }

    /// <param name="appointment">The cancelled appointment.</param>
    /// <param name="suggestions">Free times to offer instead, on the client's clock; may be empty.</param>
    /// <param name="bookingLink">The page to choose a new time for the same service, or null.</param>
    public static EmailMessage CancelledByBusiness(AppointmentSummary appointment, IReadOnlyList<DateTime> suggestions, Uri? bookingLink)
    {
        var content = new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"We are sorry: {appointment.BusinessName} had to cancel your appointment.")
            .Paragraph(Details(appointment));
        if (suggestions.Count > 0)
        {
            content.Paragraph($"These times are still free for {appointment.ServiceName}:\n{string.Join("\n", suggestions.Select(AppointmentText.When))}");
        }

        if (bookingLink is not null)
        {
            content.Link("Choose a new time", bookingLink);
        }

        return content
            .Paragraph(Contact(appointment, "To make a new appointment"))
            .ToMessage(appointment.CustomerEmail, $"Cancelled: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.BranchEmail, appointment.BusinessName);
    }

    public static EmailMessage CancelledByCustomer(AppointmentSummary appointment) =>
        new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"Your appointment with {appointment.BusinessName} is cancelled, as you asked.")
            .Paragraph(Details(appointment))
            .Paragraph(Contact(appointment, "To make a new appointment"))
            .ToMessage(appointment.CustomerEmail, $"Cancelled: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.BranchEmail, appointment.BusinessName);

    /// <summary>To the branch's managers (or the owner) when a customer cancels through their private link.</summary>
    public static EmailMessage CancellationAlert(AppointmentSummary appointment, string recipient) =>
        new EmailContent()
            .Paragraph($"A customer cancelled their appointment at {appointment.BranchName} online.")
            .Paragraph(Details(appointment))
            .Paragraph(Customer(appointment))
            .ToMessage(recipient, $"Cancelled: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.CustomerEmail);

    /// <param name="appointment">The appointment at its new time or with its new staff member.</param>
    /// <param name="previousStart">Its start before the change, on the client's clock.</param>
    /// <param name="byCustomer">Whether the customer changed it through their private link.</param>
    public static EmailMessage Moved(AppointmentSummary appointment, DateTime previousStart, bool byCustomer) =>
        new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph(byCustomer
                ? $"Your appointment with {appointment.BusinessName} is changed, as you asked. It was on {AppointmentText.When(previousStart)}; here are the new details."
                : $"{appointment.BusinessName} changed your appointment of {AppointmentText.When(previousStart)}. Here are the new details.")
            .Paragraph(Details(appointment))
            .Paragraph("The link in your confirmation email still shows your appointment.")
            .Paragraph(Contact(appointment))
            .ToMessage(appointment.CustomerEmail, $"Changed: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.BranchEmail, appointment.BusinessName);

    /// <summary>To the branch's managers (or the owner) when a customer moves their appointment online.</summary>
    public static EmailMessage MovedAlert(AppointmentSummary appointment, DateTime previousStart, string recipient) =>
        new EmailContent()
            .Paragraph($"A customer moved their appointment at {appointment.BranchName} online, from {AppointmentText.When(previousStart)} to:")
            .Paragraph(Details(appointment))
            .Paragraph(Customer(appointment))
            .ToMessage(recipient, $"Changed: {appointment.ServiceName} now on {AppointmentText.When(appointment.LocalStart)}", appointment.CustomerEmail);

    /// <param name="appointment">The appointment coming up.</param>
    /// <param name="manageLink">A private link to see, change, or cancel it; null for none (a suspended business).</param>
    public static EmailMessage Reminder(AppointmentSummary appointment, Uri? manageLink)
    {
        var content = new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"This is a reminder of your appointment with {appointment.BusinessName}.")
            .Paragraph(Details(appointment));
        if (manageLink is not null)
        {
            content.Link("See, change, or cancel your appointment", manageLink)
                .Paragraph(Contact(appointment, "If you cannot come"));
        }
        else
        {
            content.Paragraph(Contact(appointment, "If you cannot come"));
        }

        return content.ToMessage(appointment.CustomerEmail, $"Reminder: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.BranchEmail, appointment.BusinessName);
    }

    /// <summary>To the person who asked for a time but did not enter the code in time.</summary>
    /// <param name="appointment">The request.</param>
    /// <param name="bookingLink">The page to choose a time again, or null.</param>
    public static EmailMessage RequestExpired(AppointmentSummary appointment, Uri? bookingLink)
    {
        var content = new EmailContent()
            .Paragraph($"Hello {appointment.CustomerName},")
            .Paragraph($"Your appointment request with {appointment.BusinessName} was not completed: the code we emailed was not entered in time, so the time is free again and nothing is booked.")
            .Paragraph(Details(appointment));
        if (bookingLink is not null)
        {
            content.Link("Choose a time again", bookingLink);
        }

        return content
            .Paragraph("If you did not ask for an appointment, you can ignore this email.")
            .ToMessage(appointment.CustomerEmail, $"Not completed: your request for {appointment.ServiceName}", appointment.BranchEmail, appointment.BusinessName);
    }

    public static EmailMessage NewAppointmentAlert(AppointmentSummary appointment, string recipient) =>
        new EmailContent()
            .Paragraph($"A customer made an appointment online at {appointment.BranchName}.")
            .Paragraph(Details(appointment))
            .Paragraph(Customer(appointment))
            .ToMessage(recipient, $"New appointment: {appointment.ServiceName} on {AppointmentText.When(appointment.LocalStart)}", appointment.CustomerEmail);

    private static string Details(AppointmentSummary appointment) => string.Join("\n",
    [
        $"{appointment.ServiceName} ({AppointmentText.Duration(appointment.DurationMinutes)})",
        AppointmentText.When(appointment.LocalStart),
        $"With {appointment.StaffName}",
        $"At {appointment.BranchName}{(appointment.BranchAddress is { } address ? $", {address}" : "")}",
        .. appointment.Price is { } price ? [$"Price: {price}"] : Array.Empty<string>(),
    ]);

    private static string Customer(AppointmentSummary appointment) => string.Join("\n",
    [
        $"Customer: {appointment.CustomerName}",
        $"Email: {appointment.CustomerEmail}",
        $"Mobile: {appointment.CustomerMobile}",
        .. appointment.Notes is { } notes ? [$"Notes: {notes}"] : Array.Empty<string>(),
    ]);

    private static string Contact(AppointmentSummary appointment, string purpose = "To change or cancel it") =>
        (appointment.BranchPhone, appointment.BranchEmail) switch
        {
            ({ } phone, { } email) => $"{purpose}, call {phone} or email {email}.",
            ({ } phone, null) => $"{purpose}, call {phone}.",
            (null, { } email) => $"{purpose}, email {email}.",
            _ => $"{purpose}, please contact us.",
        };
}
