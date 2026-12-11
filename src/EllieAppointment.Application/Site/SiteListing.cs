using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Site;

/// <param name="Id">The branch.</param>
/// <param name="Name">Its name.</param>
/// <param name="StreetAddress">The address line, or null.</param>
/// <param name="City">Or null.</param>
/// <param name="Province">Or null.</param>
/// <param name="PostalCode">Or null.</param>
/// <param name="Phone">Or null.</param>
/// <param name="Email">Or null.</param>
/// <param name="OpeningHours">Weekly hours on the client's clock, Monday first; empty when none are set.</param>
public sealed record ListedBranch(
    Guid Id,
    string Name,
    string? StreetAddress,
    string? City,
    string? Province,
    string? PostalCode,
    string? Phone,
    string? Email,
    IReadOnlyList<WeeklyRange> OpeningHours);

/// <summary>
/// What a client's home page tells search engines about each active branch (schema.org <c>LocalBusiness</c>):
/// the address in parts, the contact details, and the weekly opening hours.
/// </summary>
public sealed class SiteListing(IScheduleStore scheduleStore)
{
    /// <returns>The active branches by name; none without a current client.</returns>
    public async Task<IReadOnlyList<ListedBranch>> LoadAsync(CancellationToken cancellationToken)
    {
        if (await scheduleStore.LoadAsync(cancellationToken) is not { } schedule)
        {
            return [];
        }

        return schedule.Branches
            .Where(branch => branch.IsActive)
            .OrderBy(branch => branch.Name)
            .Select(branch => new ListedBranch(
                branch.Id,
                branch.Name,
                branch.AddressLine,
                branch.City,
                branch.Province,
                branch.PostalCode,
                branch.Phone,
                branch.Email,
                schedule.OpeningHours(branch.Id).Ranges))
            .ToList();
    }
}
