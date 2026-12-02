using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Authorization;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// Who may open which admin area. Each policy needs a finished two-factor sign-in. Branch-level limits for branch
/// managers are checked in the Application layer, not here.
/// </summary>
public static class AdminPolicies
{
    /// <summary>Owners and branch managers of one client.</summary>
    public const string ClientAdmin = nameof(ClientAdmin);

    /// <summary>The client's owner only: services, prices, branches, and accounts.</summary>
    public const string Owner = nameof(Owner);

    public const string SuperAdmin = nameof(SuperAdmin);

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(ClientAdmin, policy => RequireClientUser(policy, AccountKind.Owner, AccountKind.BranchManager));
        options.AddPolicy(Owner, policy => RequireClientUser(policy, AccountKind.Owner));
        options.AddPolicy(SuperAdmin, policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim(AdminClaims.TwoFactor)
            .RequireRole(nameof(AccountKind.SuperAdmin)));
    }

    private static void RequireClientUser(AuthorizationPolicyBuilder policy, params AccountKind[] kinds) =>
        policy
            .RequireAuthenticatedUser()
            .RequireClaim(AdminClaims.TwoFactor)
            .RequireClaim(ClientClaims.ClientId)
            .RequireRole(kinds.Select(kind => kind.ToString()));
}
