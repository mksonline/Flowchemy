using Flowchemy.Core.Descriptors;
using Flowchemy.Core.Model;
using Flowchemy.Core.Widgets;

namespace Flowchemy.Engine;

/// <summary>A widget instance of a workflow whose type is known: its node, descriptor, configured widget and links.</summary>
/// <param name="index">The node's position in the workflow's widget list.</param>
/// <param name="node">The node from the workflow.</param>
/// <param name="descriptor">The widget type's descriptor.</param>
/// <param name="widget">A new widget with the node's properties bound.</param>
internal sealed class AnalyzedWidget(int index, WidgetNode node, WidgetDescriptor descriptor, WidgetBase widget)
{
    /// <summary>The node's position in the workflow's widget list; it breaks ties in the run order.</summary>
    public int Index { get; } = index;

    /// <summary>The widget instance id.</summary>
    public string Id { get; } = node.Id;

    /// <summary>The widget type's descriptor.</summary>
    public WidgetDescriptor Descriptor { get; } = descriptor;

    /// <summary>The configured widget that runs.</summary>
    public WidgetBase Widget { get; } = widget;

    /// <summary>The resolved links into this widget, in link order.</summary>
    public List<ResolvedLink> Incoming { get; } = [];

    /// <summary>The resolved links out of this widget, in link order.</summary>
    public List<ResolvedLink> Outgoing { get; } = [];
}
