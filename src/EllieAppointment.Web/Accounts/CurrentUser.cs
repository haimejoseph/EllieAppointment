using System.Security.Claims;

namespace EllieAppointment.Web.Accounts;

public static class CurrentUser
{
    /// <summary>The signed-in user's account ID, for "recorded by" fields.</summary>
    public static Guid IdOf(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("The user is not signed in.");
}
