using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Pages;

/// <summary>The product page on the product domain, and the client's home page on a client's site.</summary>
public partial class Home
{
    [Inject]
    private ClientContext ClientContext { get; set; } = default!;

    [Inject]
    private IConfiguration Configuration { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    /// <summary>
    /// Set in Development only: opening the app on a developer's machine leads to sign-in. Elsewhere the product
    /// domain shows its own page.
    /// </summary>
    public const string ProductPageRedirectKey = "Hosting:ProductPageRedirect";

    protected override void OnInitialized()
    {
        if (ClientContext.HostKind == HostKind.Platform && Configuration[ProductPageRedirectKey] is { Length: > 0 } redirect)
        {
            Navigation.NavigateTo(redirect);
        }
    }
}
