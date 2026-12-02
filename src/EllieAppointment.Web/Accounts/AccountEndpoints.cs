using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace EllieAppointment.Web.Accounts;

public static class AccountEndpoints
{
    /// <summary>
    /// Sign-out is a form post (with the anti-forgery token), so a link on another site cannot sign anyone out.
    /// </summary>
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(AdminAreas.Logout, async (SignInManager<AppUser> signInManager, [FromForm] string? returnUrl) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect(AdminAreas.LoginForPath(returnUrl));
        });

        return endpoints;
    }
}
