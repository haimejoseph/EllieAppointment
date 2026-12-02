using System.Security.Claims;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// Adds the account kind (as the role), the display name, and, once an authenticator is set up, the two-factor
/// marker and the client. A session from a password alone therefore has no client and cannot read client data.
/// </summary>
public sealed class AppClaimsPrincipalFactory(UserManager<AppUser> userManager, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(identity.RoleClaimType, user.Kind.ToString()));
        identity.AddClaim(new Claim(AdminClaims.FullName, user.FullName));

        if (user.TwoFactorEnabled)
        {
            identity.AddClaim(new Claim(AdminClaims.TwoFactor, "true"));
            if (user.ClientId is { } clientId)
            {
                identity.AddClaim(new Claim(ClientClaims.ClientId, clientId.ToString()));
            }
        }

        return identity;
    }
}
