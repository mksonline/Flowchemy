namespace Flowchemy.Web.Hosting;

/// <summary>The limits under the configuration key <c>Flowchemy:Limits</c> (<c>docs/ARCHITECTURE.md</c> §7).</summary>
public sealed class FlowchemyLimits
{
    /// <summary>The largest project file to import, in bytes; 5 MB by default.</summary>
    public int ImportBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>The largest file to upload, in bytes; 20 MB by default.</summary>
    public long UploadBytes { get; set; } = 20 * 1024 * 1024;

    /// <summary>The largest JSON request body, in bytes; 1 MB by default.</summary>
    public long JsonBytes { get; set; } = 1024 * 1024;

    /// <summary>How long one widget may run, in seconds; 120 by default.</summary>
    public int WidgetTimeoutSeconds { get; set; } = 120;

    /// <summary>The most widgets one run may have; 200 by default.</summary>
    public int MaxWidgetsPerRun { get; set; } = 200;

    /// <summary>The most characters of an output shown in its run preview; 1000 by default.</summary>
    public int MaxPreviewLength { get; set; } = 1000;

    /// <summary>
    /// How many sensitive requests (sign-in, setup, credential tests, imports, runs) one client address may make per
    /// minute and policy; 20 by default.
    /// </summary>
    public int SensitiveRequestsPerMinute { get; set; } = 20;
}
