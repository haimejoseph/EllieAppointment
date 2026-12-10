using Serilog.Context;
using Serilog.Core;
using Serilog.Events;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// Puts the client's ID on log lines, so a support question about one business finds its lines.
/// Requests get it from <see cref="ClientLogEnricher"/>; interactive circuits and background jobs, which have no
/// request, push it with <see cref="Push"/> around their work. Lines that are not about one client have none.
/// </summary>
public static class ClientLogging
{
    public const string PropertyName = "ClientId";

    /// <returns>Dispose to stop adding it; nothing is added when <paramref name="clientId"/> is null.</returns>
    public static IDisposable Push(Guid? clientId) =>
        clientId is { } id ? LogContext.PushProperty(PropertyName, id) : NoProperty.Instance;

    private sealed class NoProperty : IDisposable
    {
        public static readonly NoProperty Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>
/// Adds the current request's client to each log line written while the request is handled, including the request
/// summary line and unhandled errors, which are written outside the client resolution middleware.
/// </summary>
public sealed class ClientLogEnricher(IHttpContextAccessor httpContextAccessor) : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (logEvent.Properties.ContainsKey(ClientLogging.PropertyName) || httpContextAccessor.HttpContext is not { } context)
        {
            return;
        }

        try
        {
            if (context.RequestServices?.GetService<ClientContext>() is { ClientId: { } clientId })
            {
                logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(ClientLogging.PropertyName, clientId));
            }
        }
        catch (ObjectDisposedException)
        {
            // A line written after the request's services were disposed; it is not about the request any more.
        }
    }
}
