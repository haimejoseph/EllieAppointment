using System.Security.Claims;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// Identity's sign-in with one more rule: owners and branch managers of a suspended or cancelled client cannot sign
/// in, and their open sessions end at the next session check (every minute).
/// </summary>
public sealed class AppSignInManager(
    UserManager<AppUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<AppUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<AppUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<AppUser> confirmation,
    ClientAccessChecker clientAccess)
    : SignInManager<AppUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public override async Task<bool> CanSignInAsync(AppUser user) =>
        await base.CanSignInAsync(user) && await clientAccess.MayUseAdminAsync(user, CancellationToken.None);

    public override async Task<AppUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal) =>
        await base.ValidateSecurityStampAsync(principal) is { } user && await clientAccess.MayUseAdminAsync(user, CancellationToken.None)
            ? user
            : null;
}
