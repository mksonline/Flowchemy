namespace Flowchemy.Core.Model;

/// <summary>A link from an output port to an input port, each written as <c>"&lt;widgetId&gt;.&lt;portId&gt;"</c>.</summary>
/// <param name="From">The output port the value comes from, for example <c>"llm.response"</c>.</param>
/// <param name="To">The input port the value goes to, for example <c>"result.text"</c>.</param>
public sealed record Link(string From, string To);
