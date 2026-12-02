using System.Security.Claims;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using Microsoft.AspNetCore.Components.Authorization;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// Who is acting: on an interactive screen, the circuit's signed-in user; on a normal request, the request's user.
/// Null in background jobs, which the audit log records as "System".
/// </summary>
public sealed class CurrentAdminAccessor(AuthenticationStateProvider authenticationStateProvider, IHttpContextAccessor httpContextAccessor) : ICurrentAdmin
{
    public async Task<CurrentAdminInfo?> GetAsync()
    {
        ClaimsPrincipal? user;
        try
        {
            // Read at the moment of each action, which is exactly the state wanted; nothing is cached.
#pragma warning disable BL0013
            user = (await authenticationStateProvider.GetAuthenticationStateAsync()).User;
#pragma warning restore BL0013
        }
        catch (InvalidOperationException)
        {
            // Outside Blazor rendering (an endpoint or a job) the provider has no state; use the request, if any.
            user = httpContextAccessor.HttpContext?.User;
        }

        return user?.Identity?.IsAuthenticated == true
            && Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            && Enum.TryParse<AccountKind>(user.FindFirstValue(ClaimTypes.Role), out var kind)
                ? new CurrentAdminInfo(id, user.FindFirstValue(AdminClaims.FullName) ?? user.Identity.Name ?? "Unknown", kind)
                : null;
    }
}
