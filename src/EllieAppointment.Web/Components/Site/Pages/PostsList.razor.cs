using EllieAppointment.Application.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>The client's published posts, newest first, nine to a page. Not found while the Posts module is off.</summary>
public partial class PostsList
{
    [SupplyParameterFromQuery(Name = "page")]
    private int? PageNumber { get; set; }

    [Inject]
    private SitePosts Posts { get; set; } = default!;

    private SiteOverview? _site;
    private SitePostPage? _page;

    private string PageTitleText => _page!.Page > 1 ? $"Posts, page {_page.Page} | {_site!.BusinessName}" : $"Posts | {_site!.BusinessName}";

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        _page = _site is null ? null : await Posts.ListAsync(PageNumber ?? 1, _site.TimeZone, Aborted);
        if (_page is null)
        {
            Navigation.NotFound();
        }
    }

    private string Absolute(string path) => Navigation.ToAbsoluteUri(path).AbsoluteUri;
}
