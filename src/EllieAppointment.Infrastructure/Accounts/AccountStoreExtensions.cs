using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Infrastructure.Accounts;

public static class AccountStoreExtensions
{
    /// <summary>
    /// Identity for admin accounts: password and lockout rules, token providers (password reset, invite,
    /// authenticator), and the user store. The web app adds sign-in and cookies on top.
    /// <para>
    /// Users are stored through system access. Sign-in, password reset, and two-factor checks happen before the
    /// request has a client, and a user's email must be unique across every client, so Identity cannot work inside
    /// one client's context. Code that manages users for a client must still check the user's <c>ClientId</c>.
    /// </para>
    /// </summary>
    public static IdentityBuilder AddAdminIdentity(this IServiceCollection services)
    {
        services.AddScoped(serviceProvider => serviceProvider.GetRequiredService<SystemDbContextFactory>().CreateDbContext());
        services.AddSingleton<ClientAccessChecker>();
        services.AddSingleton<IAdminAccounts, AdminAccountService>();

        // A fixed name, so the create-super-admin command and the running app share keys. Keys are persisted for
        // deployed servers in Phase 10.
        services.AddDataProtection().SetApplicationName("EllieAppointment");

        // Password-set links (forgotten password, first super-admin) expire after a few hours; invites after 7 days.
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = AccountLinks.PasswordResetLifetime);
        services.AddOptions<InviteTokenProviderOptions>();

        return services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;

                // Length over composition rules (OWASP ASVS 2.1).
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                options.Tokens.AuthenticatorIssuer = "EllieAppointment";
            })
            .AddDefaultTokenProviders()
            .AddTokenProvider<InviteTokenProvider>(InviteTokenProvider.ProviderName)
            .AddEntityFrameworkStores<SystemDbContext>();
    }
}
