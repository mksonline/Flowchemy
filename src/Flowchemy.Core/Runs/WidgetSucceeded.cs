namespace Flowchemy.Core.Runs;

/// <summary>A widget has finished successfully.</summary>
/// <param name="WidgetId">The widget instance id.</param>
/// <param name="Outputs">A text preview of each output the widget set, in port order.</param>
/// <param name="ElapsedMilliseconds">How long the widget ran.</param>
public sealed record WidgetSucceeded(string WidgetId, IReadOnlyList<OutputPreview> Outputs, long ElapsedMilliseconds) : RunEvent;
