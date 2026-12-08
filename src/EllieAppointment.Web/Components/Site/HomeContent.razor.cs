using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// The sections of a client's home page: hero, about, services, branches, and contact. The same markup serves all
/// three designs; <c>site.css</c> arranges it per design. The text the super-admin leaves empty falls back to plain
/// default wording.
/// </summary>
public partial class HomeContent
{
    [Parameter, EditorRequired]
    public SiteOverview Site { get; set; } = default!;

    [Parameter, EditorRequired]
    public SiteMedia Media { get; set; } = default!;

    /// <summary>The working form on the site; a look-alike in the preview.</summary>
    [Parameter]
    public RenderFragment? ContactForm { get; set; }

    private ThemeTexts Texts => Site.Look.Texts;

    private ThemeContact Contact => Site.Look.Contact;

    private bool TakesAppointments => Site.Branches.Any(branch => branch.Services.Count > 0);

    private string Heading => Texts.HeroHeading ?? Site.BusinessName;

    private string Lead => Texts.HeroText
        ?? (TakesAppointments
            ? "Choose a service, a person, and a time that suits you. It takes a minute, and no account is needed."
            : "Online appointments are not open yet. Please contact us directly.");

    /// <summary>The first few services, as a short line above the heading in the designs that show one.</summary>
    private string? Eyebrow => Site.Services.Count > 0 ? string.Join(" · ", Site.Services.Take(3).Select(service => service.Name)) : null;

    private string DefaultAbout => Site.Branches.Count > 1
        ? $"Welcome to {Site.BusinessName}. We look forward to seeing you at any of our {Site.Branches.Count} branches."
        : $"Welcome to {Site.BusinessName}. We look forward to seeing you.";
}
