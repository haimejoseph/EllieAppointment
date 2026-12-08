using System.Threading.RateLimiting;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Accounts;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.RateLimiting;

namespace EllieAppointment.Web;

/// <summary>
/// Per-IP limits on form posts that try passwords or codes, or that send email or keep personal data: admin
/// sign-in, and every form on a client's public site (appointment details, codes, the contact form). Each has its own
/// budget per minute; everything else is unlimited. Must run after client resolution, which tells a client's site
/// apart.
/// </summary>
public static class RateLimits
{
    public const string SignInPostsPerMinuteKey = "RateLimits:SignInPostsPerMinute";
    public const string SiteFormPostsPerMinuteKey = "RateLimits:SiteFormPostsPerMinute";

    public static IServiceCollection AddRateLimits(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });

        // Configured when first used, not now, so settings added after registration (tests) still apply.
        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var signInPostsPerMinute = configuration.GetValue(SignInPostsPerMinuteKey, 20);
            var siteFormPostsPerMinute = configuration.GetValue(SiteFormPostsPerMinuteKey, 10);
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.ContentType = "text/html; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(TooManyRequestsPage, cancellationToken);
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!HttpMethods.IsPost(context.Request.Method))
                {
                    return RateLimitPartition.GetNoLimiter("");
                }

                var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                if (AdminAreas.IsSignInPath(context.Request.Path))
                {
                    return PerMinute($"sign-in:{address}", signInPostsPerMinute);
                }

                return context.RequestServices.GetRequiredService<ClientContext>().HostKind == HostKind.Client
                    ? PerMinute($"site:{address}", siteFormPostsPerMinute)
                    : RateLimitPartition.GetNoLimiter("");
            });
        });

        return services;
    }

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });

    private const string TooManyRequestsPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex">
        <title>Too many tries</title>
        </head>
        <body style="margin:0;font-family:system-ui,-apple-system,'Segoe UI',Roboto,Arial,sans-serif;background:#f3f4f6;color:#1f2937">
        <main style="max-width:480px;margin:12vh auto;padding:32px 24px;background:#fff;border-radius:12px;text-align:center">
        <h1 style="font-size:1.4rem;margin:0 0 12px">Too many tries</h1>
        <p style="margin:0;line-height:1.5">Please wait a minute, then go back and try again.</p>
        </main>
        </body>
        </html>
        """;
}
