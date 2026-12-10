using Serilog.Core;
using Serilog.Events;

namespace EllieAppointment.Web.Tests;

/// <summary>Log lines written while a test runs, to check what they hold.</summary>
public sealed class CapturedLogs : ILogEventSink
{
    private readonly List<LogEvent> _events = [];

    public IReadOnlyList<LogEvent> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    public void Emit(LogEvent logEvent)
    {
        lock (_events)
        {
            _events.Add(logEvent);
        }
    }
}
