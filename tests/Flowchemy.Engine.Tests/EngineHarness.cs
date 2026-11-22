using Flowchemy.Core.Catalog;
using Flowchemy.Core.Model;
using Flowchemy.Core.Runs;
using Flowchemy.TestKit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Flowchemy.Engine.Tests;

/// <summary>A <see cref="WorkflowRunner"/> with a fake clock and a captured log, and helpers to read its events.</summary>
internal sealed class EngineHarness
{
    public const string WorkspaceId = "workspace-1";

    public EngineHarness(EngineOptions? options = null, IWidgetCatalog? catalog = null, IServiceProvider? services = null)
    {
        Runner = new WorkflowRunner(
            catalog ?? Workflows.Catalog,
            services ?? new ServiceCollection().BuildServiceProvider(),
            options ?? new EngineOptions(),
            Time,
            new TestLoggerFactory(Logger));
    }

    public FakeTimeProvider Time { get; } = new();

    public TestLogger Logger { get; } = new();

    public WorkflowRunner Runner { get; }

    public async Task<List<RunEvent>> RunAsync(WorkflowDocument workflow, CancellationToken cancellationToken)
    {
        var events = new List<RunEvent>();
        await foreach (var runEvent in Runner.RunAsync(workflow, WorkspaceId, cancellationToken))
        {
            events.Add(runEvent);
        }

        return events;
    }

    /// <summary>Describes events in a line each, so a test can compare a whole run at once.</summary>
    public static string Describe(RunEvent runEvent) => runEvent switch
    {
        RunStarted started => $"run of {started.WorkflowId} started",
        WidgetStarted started => $"{started.WidgetId} started",
        WidgetSucceeded { Outputs.Count: 0 } succeeded => $"{succeeded.WidgetId} succeeded",
        WidgetSucceeded succeeded => $"{succeeded.WidgetId} succeeded: {string.Join(", ", succeeded.Outputs.Select(output => $"{output.PortId}={output.Text}"))}",
        WidgetFailed failed => $"{failed.WidgetId} failed: {failed.Message}",
        ResultPublished published => $"{published.WidgetId} published {published.DataType} \"{published.Title}\": {published.Value}",
        RunCompleted completed => $"run {completed.Status}",
        _ => throw new ArgumentOutOfRangeException(nameof(runEvent)),
    };
}
