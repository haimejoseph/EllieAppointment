using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.Net.Http.Headers;

namespace EllieAppointment.Web.Security;

/// <summary>
/// Browser protections on every response, and the cookie rules for every cookie the app sets.
/// <para>
/// The content security policy allows scripts only from the app itself, plus inline scripts that carry the request's
/// <see cref="CspNonce"/> (Blazor's import map). Inline styles stay allowed: MudBlazor and the site's colour variables
/// use them, and a style cannot run code. Pages may be framed only by the app itself, for the design and post
/// previews. Forms may post only to the app itself.
/// </para>
/// </summary>
public static class SecurityHeaders
{
    public static readonly TimeSpan HstsMaxAge = TimeSpan.FromDays(365);

    public static IServiceCollection AddSecurityHeaders(this IServiceCollection services, IHostEnvironment environment)
    {
        // Not for subdomains or preload lists: a client's own domain may have other subdomains that are not ours.
        services.AddHsts(options =>
        {
            options.MaxAge = HstsMaxAge;
            options.IncludeSubDomains = false;
            options.Preload = false;
        });

        services.Configure<CookiePolicyOptions>(options =>
        {
            options.HttpOnly = HttpOnlyPolicy.Always;
            options.MinimumSameSitePolicy = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
            options.Secure = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });

        services.AddAntiforgery(options => options.Cookie.Name = ".ellie.antiforgery");

        return services;
    }

    /// <summary>Place it first, so error pages and early refusals (rate limits, unknown hosts) get the headers too.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            var nonce = CspNonce.For(context);
            context.Response.OnStarting(() =>
            {
                Apply(context.Response.Headers, nonce, context.Request.IsHttps);
                return Task.CompletedTask;
            });
            return next(context);
        });

    public static string ContentSecurityPolicy(string nonce, bool isHttps) =>
        string.Join("; ",
            new[]
            {
                "default-src 'self'",
                $"script-src 'self' 'nonce-{nonce}'",
                "style-src 'self' 'unsafe-inline'",
                // Data addresses: the authenticator QR code and MudBlazor's small icons.
                "img-src 'self' data:",
                "font-src 'self' data:",
                "connect-src 'self'",
                "frame-src 'self'",
                "frame-ancestors 'self'",
                "form-action 'self'",
                "base-uri 'self'",
                "object-src 'none'",
            }.Concat(isHttps ? ["upgrade-insecure-requests"] : []));

    /// <summary>
    /// A page that sets one of these itself (a stricter referrer policy on private pages) keeps its own. The policy is
    /// always replaced: Blazor sets a policy of its own on interactive pages, with only the <c>frame-ancestors</c>
    /// rule, which ours includes.
    /// </summary>
    private static void Apply(IHeaderDictionary headers, string nonce, bool isHttps)
    {
        headers[HeaderNames.ContentSecurityPolicy] = ContentSecurityPolicy(nonce, isHttps);
        headers.TryAdd(HeaderNames.XContentTypeOptions, "nosniff");
        headers.TryAdd(HeaderNames.XFrameOptions, "SAMEORIGIN");
        headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
        headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=(), payment=(), usb=()");
        headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
    }
}
