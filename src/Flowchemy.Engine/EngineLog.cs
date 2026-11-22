using Flowchemy.Core.Runs;
using Microsoft.Extensions.Logging;

namespace Flowchemy.Engine;

/// <summary>Source-generated log messages for runs. They log ids, counts and timings, never values.</summary>
internal static partial class EngineLog
{
    /// <summary>Logs the start of a run.</summary>
    /// <param name="logger">The engine's logger.</param>
    /// <param name="runId">The run id.</param>
    /// <param name="workflowId">The workflow id.</param>
    /// <param name="widgetCount">How many widgets the workflow has.</param>
    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "Run {RunId} of workflow {WorkflowId} started with {WidgetCount} widgets")]
    public static partial void RunStarted(ILogger logger, string runId, string workflowId, int widgetCount);

    /// <summary>Logs the end of a run.</summary>
    /// <param name="logger">The engine's logger.</param>
    /// <param name="runId">The run id.</param>
    /// <param name="status">How the run ended.</param>
    /// <param name="elapsedMilliseconds">How long it took.</param>
    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Run {RunId} ended: {Status} after {ElapsedMilliseconds} ms")]
    public static partial void RunCompleted(ILogger logger, string runId, RunStatus status, long elapsedMilliseconds);

    /// <summary>Logs a widget that ran out of time.</summary>
    /// <param name="logger">The engine's logger.</param>
    /// <param name="runId">The run id.</param>
    /// <param name="widgetType">The widget type id.</param>
    /// <param name="widgetId">The widget instance id.</param>
    /// <param name="timeoutSeconds">The timeout it exceeded.</param>
    [LoggerMessage(EventId = 2003, Level = LogLevel.Warning, Message = "Run {RunId}: widget {WidgetType} ({WidgetId}) timed out after {TimeoutSeconds} s")]
    public static partial void WidgetTimedOut(ILogger logger, string runId, string widgetType, string widgetId, int timeoutSeconds);
}
