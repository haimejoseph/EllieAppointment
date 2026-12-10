using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>How customers reach the business about their details: its contact details, its branches', and the contact form.</summary>
public partial class PolicyContact
{
    [Parameter, EditorRequired]
    public SiteOverview Site { get; set; } = default!;

    private ThemeContact Contact => Site.Look.Contact;

    private IReadOnlyList<SiteBranch> BranchesWithContact =>
        Site.Branches.Where(branch => branch.Email is not null || branch.Phone is not null).ToList();
}
