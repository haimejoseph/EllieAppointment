using System.Globalization;

namespace EllieAppointment.Web.Components.Site;

/// <summary>Post dates, already in the client's time zone.</summary>
public static class PostDates
{
    /// <summary>"9 December 2026".</summary>
    public static string Display(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>For <c>datetime</c> attributes and metadata.</summary>
    public static string Machine(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
