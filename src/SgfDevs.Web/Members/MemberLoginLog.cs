using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Serilog.Context;
using Serilog.Core;
using Serilog.Events;

namespace SgfDevs.Members;

internal sealed class MemberLoginLog : ILogEventEnricher
{
    public static void Write(ILogger logger, string outcome, string requestId)
    {
        // Serilog's LogContext and ASP.NET's ILogger scopes enrich events independently.
        using var scope = LogContext.Suspend();
        using var filter = LogContext.Push(new MemberLoginLog());

        // The caller can supply the activity trace ID through traceparent.
        var activity = Activity.Current;
        try
        {
            Activity.Current = null;
            logger.LogInformation("Member login {LoginOutcome} for request {RequestId}", outcome, requestId);
        }
        finally
        {
            Activity.Current = activity;
        }
    }

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var name in logEvent.Properties.Keys)
        {
            if (name is not ("LoginOutcome" or "RequestId" or "SourceContext"))
            {
                logEvent.RemovePropertyIfPresent(name);
            }
        }
    }
}
