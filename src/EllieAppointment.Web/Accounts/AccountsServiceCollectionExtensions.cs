using System.Threading.RateLimiting;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace EllieAppointment.Web.Accounts;

public static class AccountsServiceCollectionExtensions
{
    public const string SignInRateLimitKey = "RateLimits:SignInPostsPerMinute";

    /// <summary>
    /// Admin sign-in: Identity with lockout and required authenticator 2FA, one session cookie for the admin address,
    /// the admin policies, a session check every minute, and a per-IP limit on sign-in form posts.
    /// </summary>
    public static IServiceCollection AddAdminAccounts(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, RevalidatingAuthenticationStateProvider>();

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

        services.AddIdentityCore<AppUser>(options =>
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
            .AddSignInManager<AppSignInManager>()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
            .AddDefaultTokenProviders()
            .AddAccountStore();

        // Password-set links (forgotten password, first super-admin) expire after a few hours.
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(3));
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = RevalidatingAuthenticationStateProvider.Interval);

        // A fixed name, so the create-super-admin command and the running app share keys. Keys are persisted for
        // deployed servers in Phase 10.
        services.AddDataProtection().SetApplicationName("EllieAppointment");

        services.AddAuthorization(AdminPolicies.Configure);

        services.AddRateLimiter(_ => { });

        // Configured when first used, not now, so settings added after registration (tests) still apply.
        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var signInPostsPerMinute = configuration.GetValue(SignInRateLimitKey, 20);
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                HttpMethods.IsPost(context.Request.Method) && AdminAreas.IsSignInPath(context.Request.Path)
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = signInPostsPerMinute, Window = TimeSpan.FromMinutes(1) })
                    : RateLimitPartition.GetNoLimiter(""));
        });

        return services;
    }
}
