using System.Globalization;
using System.Text.Json.Nodes;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Site;

/// <summary>
/// schema.org <c>LocalBusiness</c> data for search engines, one entry per active branch, as a JSON-LD block for the
/// home page's head.
/// <para>
/// The text comes from the client's own data, so it must not be able to end the script element: System.Text.Json's
/// default encoder writes <c>&lt;</c>, <c>&gt;</c>, and <c>&amp;</c> as <c>\u003C</c> and so on, and the block is a
/// data block (not JavaScript), which the browser never runs and the content security policy does not need to allow.
/// </para>
/// </summary>
public static class LocalBusinessData
{
    /// <param name="businessName">The client's name; with several branches each entry is "Business - Branch".</param>
    /// <param name="branches">The active branches.</param>
    /// <param name="siteUrl">The home page's absolute address.</param>
    /// <param name="imageUrl">An absolute picture address (hero or logo), or null.</param>
    public static MarkupString Script(string businessName, IReadOnlyList<ListedBranch> branches, string siteUrl, string? imageUrl) =>
        new($"<script type=\"application/ld+json\">{Json(businessName, branches, siteUrl, imageUrl)}</script>");

    public static string Json(string businessName, IReadOnlyList<ListedBranch> branches, string siteUrl, string? imageUrl)
    {
        var graph = new JsonArray();
        foreach (var branch in branches)
        {
            var entry = new JsonObject
            {
                ["@type"] = "LocalBusiness",
                ["@id"] = $"{siteUrl}#branch-{branch.Id:N}",
                ["name"] = branches.Count > 1 ? $"{businessName} - {branch.Name}" : businessName,
                ["url"] = siteUrl,
            };
            AddIfSet(entry, "telephone", branch.Phone);
            AddIfSet(entry, "email", branch.Email);
            AddIfSet(entry, "image", imageUrl);
            if (Address(branch) is { } address)
            {
                entry["address"] = address;
            }

            if (branch.OpeningHours.Count > 0)
            {
                entry["openingHoursSpecification"] = new JsonArray([.. branch.OpeningHours.Select(Hours)]);
            }

            graph.Add(entry);
        }

        return new JsonObject { ["@context"] = "https://schema.org", ["@graph"] = graph }.ToJsonString();
    }

    private static JsonObject? Address(ListedBranch branch)
    {
        var address = new JsonObject { ["@type"] = "PostalAddress" };
        AddIfSet(address, "streetAddress", branch.StreetAddress);
        AddIfSet(address, "addressLocality", branch.City);
        AddIfSet(address, "addressRegion", branch.Province);
        AddIfSet(address, "postalCode", branch.PostalCode);
        return address.Count > 1 ? address : null;
    }

    private static JsonObject Hours(WeeklyRange range) => new()
    {
        ["@type"] = "OpeningHoursSpecification",
        ["dayOfWeek"] = $"https://schema.org/{range.Day}",
        ["opens"] = Clock(range.Time.StartMinute),
        ["closes"] = Clock(range.Time.EndMinute),
    };

    /// <summary>schema.org has no 24:00; a day that runs to midnight closes at 23:59, as search engines expect.</summary>
    private static string Clock(int minute) =>
        minute >= 24 * 60 ? "23:59" : string.Create(CultureInfo.InvariantCulture, $"{minute / 60:00}:{minute % 60:00}");

    private static void AddIfSet(JsonObject target, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            target[name] = value;
        }
    }
}
