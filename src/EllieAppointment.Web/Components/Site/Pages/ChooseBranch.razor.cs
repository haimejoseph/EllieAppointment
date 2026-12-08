using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>The first step, skipped when the client has one branch.</summary>
public partial class ChooseBranch
{
    private SiteOverview? _site;

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        if (_site is null)
        {
            Navigation.NotFound();
            return;
        }

        if (_site.Branches is [var only])
        {
            Navigation.NavigateTo(SiteAreas.Branch(only.Slug));
        }
    }
}
