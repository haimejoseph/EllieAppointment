using System.Globalization;

namespace EllieAppointment.Application.Appointments;

/// <summary>How dates, times, prices, and email addresses are written for customers, on pages and in emails alike.</summary>
public static class AppointmentText
{
    private static readonly CultureInfo _english = CultureInfo.GetCultureInfo("en-US");

    /// <summary>"Tuesday, 8 December 2026".</summary>
    public static string Date(DateOnly date) => date.ToString("dddd, d MMMM yyyy", _english);

    /// <summary>"9:30 AM".</summary>
    public static string Time(DateTime local) => local.ToString("h:mm tt", _english);

    /// <summary>"Tuesday, 8 December 2026 at 9:30 AM".</summary>
    public static string When(DateTime local) => $"{Date(DateOnly.FromDateTime(local))} at {Time(local)}";

    /// <summary>"1 hr 30 min", "45 min".</summary>
    public static string Duration(int minutes) => (minutes / 60, minutes % 60) switch
    {
        (0, var rest) => $"{rest} min",
        (var hours, 0) => $"{hours} hr",
        (var hours, var rest) => $"{hours} hr {rest} min",
    };

    /// <summary>"PHP 1,800" or "PHP 350.50".</summary>
    public static string Price(decimal price, string currency) => $"{currency} {price.ToString("#,0.##", _english)}";

    /// <summary>"j***@example.com": enough for the customer to recognize, too little for anyone else to use.</summary>
    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        return at <= 0 ? "your email" : $"{email[0]}***{email[at..]}";
    }
}
