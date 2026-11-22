using System.Text.Json.Nodes;
using Flowchemy.Core.Catalog;
using Flowchemy.Core.Model;
using Flowchemy.Engine.Tests.SampleWidgets;
using Flowchemy.TestKit.SampleWidgets;

namespace Flowchemy.Engine.Tests;

/// <summary>Builds small workflows for engine tests from the sample widgets.</summary>
internal static class Workflows
{
    /// <summary>Every sample widget the engine tests use.</summary>
    public static WidgetCatalog Catalog { get; } = new(
    [
        typeof(SourceWidget), typeof(DocumentsWidget), typeof(JoinWidget), typeof(UpperWidget), typeof(SinkWidget),
        typeof(DocumentsSinkWidget), typeof(NumberWidget), typeof(QuietWidget), typeof(PickyWidget), typeof(WhoWidget),
        typeof(FailingWidget), typeof(RefusingWidget), typeof(WaitingWidget),
    ]);

    public static WidgetNode Node(string id, string type, JsonObject? properties = null) =>
        new() { Id = id, Type = type, Version = 1, Position = new Position(0, 0), Properties = properties };

    public static WorkflowDocument Workflow(IEnumerable<WidgetNode> widgets, params (string From, string To)[] links) => new()
    {
        Id = "main",
        Name = "Main",
        Widgets = [.. widgets],
        Links = [.. links.Select(link => new Link(link.From, link.To))],
    };
}
