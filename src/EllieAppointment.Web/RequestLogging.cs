using System.Text.RegularExpressions;
using Serilog.AspNetCore;
using Serilog.Core;
using Serilog.Events;

namespace EllieAppointment.Web;

/// <summary>
/// One summary line per request, and no secrets on any line: the private manage links and the super-admin's preview
/// carry a token in their path, which would let anyone reading the logs open a customer's appointment. ASP.NET Core
/// puts the path on every line written during a request, so <see cref="SafeRequestPathEnricher"/> hides it there
/// too. Query strings, where password-reset and invite codes travel, are never logged.
/// </summary>
public static partial class RequestLogging
{
    public const string PathProperty = "RequestPath";
    public const string Hidden = "{hidden}";

    /// <param name="options">Serilog's request logging options.</param>
    /// <param name="services">The app's services; the summary goes to this app's logger, not the process-wide one.</param>
    public static void Configure(RequestLoggingOptions options, IServiceProvider services)
    {
        options.Logger = services.GetRequiredService<Serilog.ILogger>();
        options.IncludeQueryInRequestPath = false;
        options.GetMessageTemplateProperties = (context, requestPath, elapsed, statusCode) =>
        [
            new LogEventProperty("RequestMethod", new ScalarValue(context.Request.Method)),
            new LogEventProperty(PathProperty, new ScalarValue(SafePath(requestPath))),
            new LogEventProperty("StatusCode", new ScalarValue(statusCode)),
            new LogEventProperty("Elapsed", new ScalarValue(elapsed)),
        ];
    }

    public static string SafePath(string path) => Secrets().Replace(path, match => match.Groups["before"].Value + Hidden);

    [GeneratedRegex(@"(?<before>^/my-appointment/|/preview/)[^/?]+", RegexOptions.IgnoreCase)]
    private static partial Regex Secrets();
}

/// <summary>Hides tokens in the request path that ASP.NET Core adds to every line written during a request.</summary>
public sealed class SafeRequestPathEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (logEvent.Properties.TryGetValue(RequestLogging.PathProperty, out var value)
            && value is ScalarValue { Value: string path }
            && RequestLogging.SafePath(path) is var safe
            && safe != path)
        {
            logEvent.AddOrUpdateProperty(new LogEventProperty(RequestLogging.PathProperty, new ScalarValue(safe)));
        }
    }
}
