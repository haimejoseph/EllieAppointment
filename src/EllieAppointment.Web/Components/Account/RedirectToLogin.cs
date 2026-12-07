using System.Security.Claims;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Account;

/// <summary>
/// Used by interactive pages, where the request's own authorization check no longer runs: signed out (or the
/// session check ended the session) goes to the right sign-in page, signed in without access to "access denied".
/// A full page load, so the cookie is read again. It renders nothing, so it has no markup file.
/// </summary>
public sealed class RedirectToLogin : ComponentBase
{
    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Parameter, EditorRequired]
    public ClaimsPrincipal User { get; set; } = default!;

    protected override void OnInitialized()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            var returnUrl = "/" + Navigation.ToBaseRelativePath(Navigation.Uri);
            Navigation.NavigateTo($"{AdminAreas.LoginForPath(returnUrl)}?ReturnUrl={Uri.EscapeDataString(returnUrl)}", forceLoad: true);
        }
        else
        {
            Navigation.NavigateTo(AdminAreas.AccessDenied, forceLoad: true);
        }
    }
}
