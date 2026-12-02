using EllieAppointment.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Infrastructure.Accounts;

public static class AccountStoreExtensions
{
    /// <summary>
    /// Stores Identity users through system access. Sign-in, password reset, and two-factor checks happen before the
    /// request has a client, and a user's email must be unique across every client, so Identity cannot work inside
    /// one client's context. Code that manages users for a client must still check the user's <c>ClientId</c>.
    /// </summary>
    public static IdentityBuilder AddAccountStore(this IdentityBuilder builder)
    {
        builder.Services.AddScoped(serviceProvider =>
            serviceProvider.GetRequiredService<SystemDbContextFactory>().CreateDbContext());
        builder.Services.AddSingleton<ClientAccessChecker>();

        return builder.AddEntityFrameworkStores<SystemDbContext>();
    }
}
