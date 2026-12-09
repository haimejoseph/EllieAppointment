using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// One published post, with a description and picture for search engines and shared links. Drafts, other clients'
/// posts, and every post while the Posts module is off are not found.
/// </summary>
public partial class PostDetail
{
    [Parameter]
    public string Slug { get; set; } = "";

    [Inject]
    private SitePosts Posts { get; set; } = default!;

    private SiteOverview? _site;
    private SitePost? _post;
    private SiteMedia? _media;

    private string CanonicalUrl => Absolute(SiteAreas.Post(_post!.Slug));

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        _post = _site is null ? null : await Posts.FindAsync(Slug, _site.TimeZone, Aborted);
        if (_post is null)
        {
            Navigation.NotFound();
            return;
        }

        _media = ThemeAssets.Live(_site!.Look);
    }

    private string Absolute(string path) => Navigation.ToAbsoluteUri(path).AbsoluteUri;
}
