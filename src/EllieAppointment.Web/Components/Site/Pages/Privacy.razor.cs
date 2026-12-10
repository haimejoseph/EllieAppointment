using EllieAppointment.Application.Site;

namespace EllieAppointment.Web.Components.Site.Pages;

public partial class Privacy
{
    private SiteOverview? _site;

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        if (_site is null)
        {
            Navigation.NotFound();
        }
    }
}
