using EllieAppointment.Application.Validation;
using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Appointments;

/// <summary>The checks on contact details typed in on the public site, with messages fit to show next to the form.</summary>
internal static class ContactInput
{
    public const string SpamRefused = "Your request could not be sent. Please try again.";

    /// <returns>Null when everything is fine, and then <paramref name="normalizedEmail"/> is the trimmed address.</returns>
    public static string? Problem(string? name, string? email, string? mobile, bool mobileRequired, bool acceptedPrivacyNotice, out string normalizedEmail)
    {
        normalizedEmail = "";
        if (!Customer.IsValidName(name))
        {
            return $"Enter your name, up to {Customer.MaxNameLength} characters.";
        }

        if (!EmailAddresses.TryNormalize(email, out var address))
        {
            return "Enter a valid email address.";
        }

        normalizedEmail = address;

        if ((mobileRequired || !string.IsNullOrWhiteSpace(mobile)) && !Customer.IsValidMobile(mobile))
        {
            return "Enter a valid mobile number, for example 0917 123 4567.";
        }

        return acceptedPrivacyNotice ? null : "Please agree to the privacy notice so we can use your details.";
    }

    /// <summary>A filled-in honeypot: a field people cannot see, which only bots fill.</summary>
    public static bool IsSpam(string? honeypot) => !string.IsNullOrEmpty(honeypot);
}
