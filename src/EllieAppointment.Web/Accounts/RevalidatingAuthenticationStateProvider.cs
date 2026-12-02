using System.Security.Claims;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// An interactive admin screen keeps its connection open without new requests, so the cookie check never runs.
/// This repeats it every minute: the account still exists, its security stamp is unchanged (password reset,
/// authenticator reset, removed access), and its client is still active. Otherwise the screen signs out.
/// </summary>
public sealed class RevalidatingAuthenticationStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopeFactory,
    IOptions<IdentityOptions> options)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override TimeSpan RevalidationInterval => Interval;

    protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        if (await userManager.GetUserAsync(authenticationState.User) is not { } user)
        {
            return false;
        }

        var principalStamp = authenticationState.User.FindFirstValue(options.Value.ClaimsIdentity.SecurityStampClaimType);
        if (principalStamp != await userManager.GetSecurityStampAsync(user))
        {
            return false;
        }

        return await scope.ServiceProvider.GetRequiredService<ClientAccessChecker>().MayUseAdminAsync(user, cancellationToken);
    }
}
