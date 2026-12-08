using EllieAppointment.Application.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>"Any available" or one of the people who perform the service at the branch.</summary>
public partial class ChooseStaff
{
    [Parameter]
    public string BranchSlug { get; set; } = "";

    [Parameter]
    public Guid ServiceId { get; set; }

    private SiteOverview? _site;
    private SiteBranch? _branch;
    private SiteService? _service;
    private (int Step, int Steps) _step;

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        _branch = _site?.FindBranch(BranchSlug);
        _service = _branch?.FindService(ServiceId);
        if (_site is null || _service is null)
        {
            Navigation.NotFound();
            return;
        }

        _step = StepOf(_site, 2);
    }
}
