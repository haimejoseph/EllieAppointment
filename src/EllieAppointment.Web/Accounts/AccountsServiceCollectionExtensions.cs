using EllieAppointment.Application.Audit;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Accounts;

public static class AccountsServiceCollectionExtensions
{
    /// <summary>
    /// Admin sign-in: Identity with lockout and required authenticator 2FA, one session cookie for the admin address,
    /// the admin policies, and a session check every minute. Sign-in posts are rate limited in <see cref="RateLimits"/>.
    /// </summary>
    public static IServiceCollection AddAdminAccounts(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, RevalidatingAuthenticationStateProvider>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentAdmin, CurrentAdminAccessor>();

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = ".ellie.admin";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.LoginPath = AdminAreas.AdminLogin;
            options.AccessDeniedPath = AdminAreas.AccessDenied;
            // Only this event is replaced: Identity's own events check the session (security stamp) on requests.
            // The super-admin area has its own sign-in page.
            options.Events.OnRedirectToLogin = context =>
            {
                var returnUrl = context.Request.PathBase + context.Request.Path + context.Request.QueryString;
                context.Response.Redirect($"{AdminAreas.LoginForPath(context.Request.Path)}?ReturnUrl={Uri.EscapeDataString(returnUrl)}");
                return Task.CompletedTask;
            };
        });

        services.AddAdminIdentity()
            .AddSignInManager<AppSignInManager>()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = RevalidatingAuthenticationStateProvider.Interval);

        services.AddAuthorization(AdminPolicies.Configure);

        return services;
    }
}
