using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Web.Components.Super;

/// <summary>Formatting for the super-admin screens, which show times in the product's home time zone.</summary>
public static class SuperAdminDisplay
{
    private static readonly TimeZoneInfo _homeZone = TimeZoneInfo.FindSystemTimeZoneById(Client.DefaultTimeZone);

    /// <summary>IANA time zones for the pickers, whatever the server's own naming (Windows or Linux).</summary>
    public static IReadOnlyList<string> TimeZones { get; } = TimeZoneInfo.GetSystemTimeZones()
        .Select(zone => zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : null)
        .OfType<string>()
        .Where(Client.IsValidTimeZone)
        .Distinct()
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>The design's name with a short description, for choosing one.</summary>
    public static string Design(SiteDesign design) => design switch
    {
        SiteDesign.Bold => "Bold: dark bands, a full-width photo, square corners",
        SiteDesign.Elegant => "Elegant: serif headings, an arched photo, thin lines",
        _ => "Fresh: light and rounded, a centered hero, service cards",
    };

    public static string Date(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _homeZone).ToString("yyyy-MM-dd");

    public static string DateTime(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _homeZone).ToString("yyyy-MM-dd HH:mm");

    public static Task<IEnumerable<string>> SearchTimeZonesAsync(string? text, CancellationToken cancellationToken) =>
        Task.FromResult(string.IsNullOrWhiteSpace(text)
            ? TimeZones.AsEnumerable()
            : TimeZones.Where(zone => zone.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)));
}
