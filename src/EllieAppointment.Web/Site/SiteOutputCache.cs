using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Net.Http.Headers;

namespace EllieAppointment.Web.Site;

/// <summary>
/// Output caching for the client sites' answers that are the same for every visitor: the sitemap and robots.txt.
/// <para>
/// Not for pages: Blazor puts a per-visitor antiforgery token into every server-rendered page (and marks it
/// <c>no-store</c>), so a cached page would hand one visitor's token to the next. Pages are rendered for each
/// request; the load tests show that is fast enough.
/// </para>
/// <para>
/// Entries are keyed by the client ID (hard rule 4) and the host, kept for <see cref="Duration"/>, and tagged with
/// the client, so any admin change for that client clears them at once (see <see cref="SiteCacheClearingAuditLog"/>).
/// </para>
/// </summary>
public static class SiteOutputCache
{
    public const string PolicyName = "site-answer";

    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(60);

    public static string TagFor(Guid clientId) => $"client:{clientId:N}";

    public static IServiceCollection AddSiteOutputCache(this IServiceCollection services)
    {
        services.AddOutputCache(options => options.AddPolicy(PolicyName, new SitePagePolicy()));

        // Every admin change for a client is audited after it succeeds, so clearing there covers posts and anything
        // else without each handler knowing about the cache.
        var audit = services.Single(service => service.ServiceType == typeof(IAuditLog));
        var implementation = audit.ImplementationType ?? throw new InvalidOperationException("IAuditLog must be registered by type.");
        services.Remove(audit);
        services.AddScoped<IAuditLog>(provider => new SiteCacheClearingAuditLog(
            (IAuditLog)ActivatorUtilities.CreateInstance(provider, implementation), provider.GetRequiredService<IOutputCacheStore>()));
        return services;
    }

    private sealed class SitePagePolicy : IOutputCachePolicy
    {
        public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
        {
            var http = context.HttpContext;
            var client = http.RequestServices.GetRequiredService<ClientContext>();
            var cacheable = client is { HostKind: HostKind.Client, ClientId: { } }
                && (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
                && http.User.Identity?.IsAuthenticated != true;

            context.EnableOutputCaching = cacheable;
            context.AllowCacheLookup = cacheable;
            context.AllowCacheStorage = cacheable;
            // No request coalescing: with it, an entry could be stored again just after an admin change cleared it
            // (seen in tests), showing the old answer for another minute. These answers are cheap to make twice.
            context.AllowLocking = false;
            if (cacheable)
            {
                var clientId = client.ClientId!.Value;
                context.ResponseExpirationTimeSpan = Duration;
                context.Tags.Add(TagFor(clientId));
                context.CacheVaryByRules.VaryByValues["client"] = clientId.ToString("N");
                context.CacheVaryByRules.VaryByHost = true;
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation) => ValueTask.CompletedTask;

        /// <summary>Only complete, ordinary answers: no error, redirect, or cookie is ever replayed to someone else.</summary>
        public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
        {
            var response = context.HttpContext.Response;
            if (response.StatusCode != StatusCodes.Status200OK || response.Headers.ContainsKey(HeaderNames.SetCookie))
            {
                context.AllowCacheStorage = false;
            }

            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Records the audit entry, then clears the client's cached site pages.</summary>
internal sealed class SiteCacheClearingAuditLog(IAuditLog inner, IOutputCacheStore cache) : IAuditLog
{
    public async Task RecordAsync(Guid? clientId, string action, string summary, Guid? targetId, CancellationToken cancellationToken, CurrentAdminInfo? actor = null)
    {
        await inner.RecordAsync(clientId, action, summary, targetId, cancellationToken, actor);
        if (clientId is { } id)
        {
            await cache.EvictByTagAsync(SiteOutputCache.TagFor(id), cancellationToken);
        }
    }

    public Task<IReadOnlyList<AuditEntryInfo>> ListAsync(Guid? clientId, int limit, CancellationToken cancellationToken) =>
        inner.ListAsync(clientId, limit, cancellationToken);
}
