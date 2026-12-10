using System.Globalization;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// Facts the privacy policy and terms state. The text is fixed in the pages; change <see cref="Updated"/> with it.
/// The legal drafts for lawyer review are in <c>docs/legal/</c>.
/// </summary>
public static class SitePolicies
{
    public static readonly DateOnly Updated = new(2026, 12, 10);

    public static int KeptAfterCancelledDays => Client.DataKeptAfterCancelledDays;

    public static string UpdatedMachine => Updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string UpdatedDisplay => Updated.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
}
