using EllieAppointment.Application.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>The services offered at the branch. Its address is also the branch's direct appointment link.</summary>
public partial class ChooseService
{
    [Parameter]
    public string BranchSlug { get; set; } = "";

    private SiteOverview? _site;
    private SiteBranch? _branch;
    private (int Step, int Steps) _step;

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        _branch = _site?.FindBranch(BranchSlug);
        if (_site is null || _branch is null)
        {
            Navigation.NotFound();
            return;
        }

        _step = StepOf(_site, 1);
    }
}
