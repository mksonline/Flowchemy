namespace Flowchemy.Engine;

/// <summary>
/// The engine's limits. Property names match the configuration keys under <c>Flowchemy:Limits</c>
/// (<c>docs/ARCHITECTURE.md</c> §7), so a host can bind them directly.
/// </summary>
public sealed record EngineOptions
{
    /// <summary>The most widgets one run may have (FCH4007 beyond it); 200 by default.</summary>
    public int MaxWidgetsPerRun { get; init; } = 200;

    /// <summary>How long one widget may run before it fails with a timeout; 120 seconds by default.</summary>
    public int WidgetTimeoutSeconds { get; init; } = 120;

    /// <summary>The most characters of an output shown in its run preview; 1000 by default.</summary>
    public int MaxPreviewLength { get; init; } = 1000;
}
