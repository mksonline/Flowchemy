using System.Runtime.CompilerServices;
using Flowchemy.Core.Catalog;
using Flowchemy.Core.Data;
using Flowchemy.Core.Model;
using Flowchemy.Core.Runs;
using Flowchemy.Core.Validation;
using Flowchemy.Core.Widgets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Flowchemy.Engine;

/// <summary>
/// Runs workflows: checks them, orders their widgets and runs the widgets one at a time, streaming
/// <see cref="RunEvent"/>s (<c>docs/ARCHITECTURE.md</c> §6). Register it scoped with
/// <see cref="EngineServiceCollectionExtensions.AddFlowchemyEngine"/>, so widgets get the services of the request that
/// started the run.
/// </summary>
public sealed class WorkflowRunner
{
    private readonly IWidgetCatalog _catalog;
    private readonly IServiceProvider _services;
    private readonly EngineOptions _options;
    private readonly TimeProvider _time;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger _logger;

    /// <summary>Creates a runner.</summary>
    /// <param name="catalog">The widget types workflows may use.</param>
    /// <param name="services">The services widgets get through <see cref="IWidgetContext.Services"/>.</param>
    /// <param name="options">The limits.</param>
    /// <param name="timeProvider">The clock for timeouts and timings.</param>
    /// <param name="loggerFactory">Creates the engine's and the widgets' loggers; nothing is logged when <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">A limit in <paramref name="options"/> is below 1.</exception>
    public WorkflowRunner(
        IWidgetCatalog catalog, IServiceProvider services, EngineOptions options, TimeProvider timeProvider, ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxWidgetsPerRun, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.WidgetTimeoutSeconds, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxPreviewLength, 1, nameof(options));
        _catalog = catalog;
        _services = services;
        _options = options;
        _time = timeProvider;
        _loggers = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = _loggers.CreateLogger<WorkflowRunner>();
    }

    /// <summary>
    /// Runs a workflow. The stream starts with <see cref="RunStarted"/> and always ends with <see cref="RunCompleted"/>:
    /// after the checks find errors (on a run, an unlinked required input is one), after a widget fails, when the run is
    /// cancelled, or when every widget has succeeded. Failed and cancelled runs don't throw. Widget code is wrapped by
    /// <see cref="WidgetBase"/>; widget classes, their checks and data converters are trusted like the engine itself.
    /// </summary>
    /// <param name="workflow">The workflow to run.</param>
    /// <param name="workspaceId">The workspace that owns the workflow; widgets see it in <see cref="IWidgetContext.Run"/>.</param>
    /// <param name="cancellationToken">Cancels the run, which then ends with <see cref="RunStatus.Cancelled"/>.</param>
    /// <returns>The run's events, as they happen.</returns>
    /// <exception cref="ArgumentException"><paramref name="workspaceId"/> is empty.</exception>
    public IAsyncEnumerable<RunEvent> RunAsync(WorkflowDocument workflow, string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceId);
        return RunCoreAsync(workflow, workspaceId, cancellationToken);
    }

    private async IAsyncEnumerable<RunEvent> RunCoreAsync(
        WorkflowDocument workflow, string workspaceId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var runId = Guid.NewGuid().ToString("N");
        var started = _time.GetTimestamp();
        EngineLog.RunStarted(_logger, runId, workflow.Id, workflow.Widgets.Count);
        yield return new RunStarted(runId, workflow.Id);

        var (order, issues) = Prepare(workflow);
        if (issues.Any(issue => issue.Severity == IssueSeverity.Error))
        {
            yield return Complete(runId, RunStatus.Failed, issues, started);
            yield break;
        }

        var outputs = new Dictionary<(string WidgetId, string PortId), object>();
        foreach (var widget in order)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                yield return Complete(runId, RunStatus.Cancelled, issues, started);
                yield break;
            }

            yield return new WidgetStarted(widget.Id);
            var outcome = await ExecuteAsync(widget, new RunInfo(runId, workspaceId, widget.Id), outputs, cancellationToken).ConfigureAwait(false);
            if (outcome.Status != RunStatus.Succeeded)
            {
                if (outcome.Failure is not null)
                {
                    yield return outcome.Failure;
                }

                yield return Complete(runId, outcome.Status, issues, started);
                yield break;
            }

            yield return new WidgetSucceeded(widget.Id, Previews(widget, outputs), outcome.ElapsedMilliseconds);
            foreach (var result in outcome.Published)
            {
                yield return result;
            }
        }

        yield return Complete(runId, RunStatus.Succeeded, issues, started);
    }

    /// <summary>Checks the run size and the workflow, returning the run order and the issues as a run sees them.</summary>
    private (IReadOnlyList<AnalyzedWidget> Order, IReadOnlyList<ValidationIssue> Issues) Prepare(WorkflowDocument workflow)
    {
        if (workflow.Widgets.Count > _options.MaxWidgetsPerRun)
        {
            var issue = ValidationIssue.Error(
                IssueCodes.TooManyWidgets,
                $"The workflow has {workflow.Widgets.Count} widgets, but a run can have at most {_options.MaxWidgetsPerRun}.",
                "Split it into smaller workflows, or ask whoever runs this Flowchemy server to raise Flowchemy:Limits:MaxWidgetsPerRun.");
            return ([], [issue.AtPath("widgets")]);
        }

        // On a run, every required input must be linked (docs/WORKFLOW_FORMAT.md §5).
        var analysis = WorkflowAnalysis.Create(workflow, _catalog);
        var issues = analysis.Issues
            .Select(issue => issue.Code == IssueCodes.RequiredInputNotLinked ? issue with { Severity = IssueSeverity.Error } : issue)
            .ToList();
        return (analysis.Order, issues);
    }

    private async Task<WidgetOutcome> ExecuteAsync(
        AnalyzedWidget widget, RunInfo run, Dictionary<(string WidgetId, string PortId), object> outputs, CancellationToken cancellationToken)
    {
        var context = new RunWidgetContext(widget, outputs, _catalog.DataTypes, _services, _loggers.CreateLogger(widget.Widget.GetType()), run);
        var started = _time.GetTimestamp();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(_options.WidgetTimeoutSeconds), _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await widget.Widget.ExecuteAsync(context, linked.Token).ConfigureAwait(false);
        }
        catch (WidgetException exception)
        {
            return Failed(widget, exception.Message, exception.Recommendation);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new WidgetOutcome(RunStatus.Cancelled, null, [], 0);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            EngineLog.WidgetTimedOut(_logger, run.RunId, widget.Descriptor.TypeId, widget.Id, _options.WidgetTimeoutSeconds);
            return Failed(
                widget,
                $"{widget.Descriptor.Name} didn't finish within {_options.WidgetTimeoutSeconds} seconds.",
                "Try again. If it keeps happening, ask whoever runs this Flowchemy server to raise Flowchemy:Limits:WidgetTimeoutSeconds.");
        }

        return new WidgetOutcome(RunStatus.Succeeded, null, context.Published, (long)_time.GetElapsedTime(started).TotalMilliseconds);
    }

    private List<OutputPreview> Previews(AnalyzedWidget widget, Dictionary<(string WidgetId, string PortId), object> outputs)
    {
        var previews = new List<OutputPreview>();
        foreach (var port in widget.Descriptor.Outputs)
        {
            if (outputs.TryGetValue((widget.Id, port.Id), out var value))
            {
                previews.Add(new OutputPreview(port.Id, port.DataType, Preview(value, port.DataType)));
            }
        }

        return previews;
    }

    /// <summary>The value as text (converted when it isn't text), cut to the preview length without splitting a character.</summary>
    private string Preview(object value, string dataType)
    {
        var text = value as string ?? _catalog.DataTypes.FindConverter(dataType, BuiltInDataTypes.Text.Id)?.Convert(value) as string;
        if (text is null)
        {
            return string.Empty;
        }

        var length = _options.MaxPreviewLength;
        if (text.Length <= length)
        {
            return text;
        }

        if (char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return string.Concat(text.AsSpan(0, length), "…");
    }

    private RunCompleted Complete(string runId, RunStatus status, IReadOnlyList<ValidationIssue> issues, long started)
    {
        var elapsed = (long)_time.GetElapsedTime(started).TotalMilliseconds;
        EngineLog.RunCompleted(_logger, runId, status, elapsed);
        return new RunCompleted(status, issues, elapsed);
    }

    private static WidgetOutcome Failed(AnalyzedWidget widget, string message, string? recommendation) =>
        new(RunStatus.Failed, new WidgetFailed(widget.Id, message, recommendation), [], 0);

    /// <summary>How one widget's execution ended.</summary>
    /// <param name="Status">Succeeded, failed or cancelled.</param>
    /// <param name="Failure">The event to report when it failed.</param>
    /// <param name="Published">The results it published when it succeeded.</param>
    /// <param name="ElapsedMilliseconds">How long it ran when it succeeded.</param>
    private sealed record WidgetOutcome(RunStatus Status, WidgetFailed? Failure, IReadOnlyList<ResultPublished> Published, long ElapsedMilliseconds);
}
