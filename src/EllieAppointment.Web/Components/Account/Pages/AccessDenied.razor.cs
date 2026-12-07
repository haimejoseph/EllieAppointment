using System.Security.Claims;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class AccessDenied
{
    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private string? _home;

    [CascadingParameter]
    private HttpContext HttpContext { get; set; } = default!;

    protected override void OnInitialized()
    {
        var user = HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return;
        }

        // Signed in with a password but no authenticator yet: setting it up is the only way forward.
        if (!user.HasClaim(claim => claim.Type == AdminClaims.TwoFactor))
        {
            Navigation.NavigateTo(AdminAreas.SetupAuthenticator);
            return;
        }

        _home = Enum.TryParse<AccountKind>(user.FindFirstValue(ClaimTypes.Role), out var kind) ? AdminAreas.HomeFor(kind) : AdminAreas.AdminHome;
    }
}
