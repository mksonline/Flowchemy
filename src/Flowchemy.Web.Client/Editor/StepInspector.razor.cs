using System.Globalization;
using Flowchemy.Core.Runs;
using Flowchemy.Core.Validation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Flowchemy.Web.Client.Editor;

/// <summary>
/// The run panel as the Step Inspector (R1.29, R1.53, DEC-050), docked on the right of the canvas: Run and Cancel, the
/// published results with a copy button, and three tabs. <b>Console</b> lists the run's events, filtered by widget or
/// level and searchable; <b>Step</b> shows the selected widget's inputs, outputs, time and cache hit, with Run this
/// step; <b>Issues</b> lists the checks' issues, failures and recommendations. Choosing a step selects its widget, and
/// selecting a widget shows its step. It shows only what the run events carry: names, never secret values.
/// </summary>
public sealed partial class StepInspector : IDisposable
{
    /// <summary>The Step tab's index.</summary>
    public const int StepTab = 1;

    private string? _widgetFilter;
    private RunLevel? _levelFilter;
    private string _search = string.Empty;

    /// <summary>Gets or sets the editor session.</summary>
    [CascadingParameter]
    public EditorSession Session { get; set; } = default!;

    /// <summary>Gets or sets whether runs reuse cached steps.</summary>
    [Parameter]
    public bool UseCache { get; set; } = true;

    /// <summary>Gets or sets the callback when Reuse cached steps changes.</summary>
    [Parameter]
    public EventCallback<bool> UseCacheChanged { get; set; }

    /// <summary>Gets or sets the callback that starts a run: the widget id for Run this step, or <see langword="null"/>.</summary>
    [Parameter]
    public EventCallback<string?> OnRun { get; set; }

    /// <summary>Gets or sets the callback that cancels the run.</summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <summary>Gets or sets the callback that closes the panel.</summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    /// <summary>Gets or sets the open tab: 0 Console, 1 Step, 2 Issues.</summary>
    [Parameter]
    public int Tab { get; set; }

    /// <summary>Gets or sets the callback when the open tab changes.</summary>
    [Parameter]
    public EventCallback<int> TabChanged { get; set; }

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private RunMonitor Run => Session.Run;

    /// <inheritdoc />
    public void Dispose() => Session.Changed -= Refresh;

    /// <inheritdoc />
    protected override void OnInitialized() => Session.Changed += Refresh;

    // A widget selected on the canvas, or a run event, changes the session: show it here too.
    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private StepState? SelectedStep => Session.Selected is { } id ? Run.StepOf(id) : null;

    private string? SelectedLabel => Session.Selected is { } id ? LabelOf(id) : null;

    private string StatusText => Run switch
    {
        { IsRunning: true } => "Running…",
        { Status: RunStatus.Succeeded } => $"Finished in {Seconds(Run.ElapsedMilliseconds)}.",
        { Status: RunStatus.Failed } => "The run failed. See Issues.",
        { Status: RunStatus.Cancelled } => "The run was cancelled.",
        _ => "Press Run to run the workflow as it is on the canvas, unsaved changes included.",
    };

    private IEnumerable<ConsoleEntry> FilteredConsole => Run.Console.Where(entry =>
        (_widgetFilter is null || entry.WidgetId == _widgetFilter)
        && (_levelFilter is null || entry.Level == _levelFilter)
        && (_search.Length == 0 || entry.Text.Contains(_search, StringComparison.OrdinalIgnoreCase)));

    private IEnumerable<(string Id, string Label)> Widgets => Session.Model.Nodes.Select(node => (node.Id, node.DisplayName));

    /// <summary>Formats milliseconds for people: "120 ms" or "2.5 s".</summary>
    /// <param name="milliseconds">The duration.</param>
    /// <returns>The text.</returns>
    public static string Seconds(long? milliseconds) => milliseconds switch
    {
        null => "—",
        < 1000 => string.Create(CultureInfo.InvariantCulture, $"{milliseconds} ms"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{milliseconds / 1000.0:0.0#} s"),
    };

    private string LabelOf(string widgetId) => Session.Model.Find(widgetId)?.DisplayName ?? widgetId;

    private string SourceOf(InputPreview input) =>
        $"{LabelOf(input.FromWidgetId)} · {input.FromPortId}" + (input.Name is { } name ? $" → {name}" : string.Empty);

    private Task RunAllAsync() => OnRun.InvokeAsync(null);

    private Task RunStepAsync() => OnRun.InvokeAsync(Session.Selected);

    private async Task ShowStepAsync(string? widgetId)
    {
        if (widgetId is null)
        {
            return;
        }

        Session.Selected = widgetId;
        await TabChanged.InvokeAsync(StepTab);
    }

    private void SetWidgetFilter(string? widgetId) => _widgetFilter = string.IsNullOrEmpty(widgetId) ? null : widgetId;

    private void SetLevelFilter(RunLevel? level) => _levelFilter = level;

    private void SetSearch(string? text) => _search = text?.Trim() ?? string.Empty;

    private async Task CopyAsync(string text)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
            Snackbar.Add("Copied.", Severity.Success);
        }
        catch (JSException)
        {
            Snackbar.Add("The browser didn't allow copying. Select the text and copy it instead.", Severity.Warning);
        }
    }

    private static string IconOf(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => Icons.Material.Filled.Error,
        IssueSeverity.Warning => Icons.Material.Filled.Warning,
        _ => Icons.Material.Filled.Lightbulb,
    };

    private static Color ColorOf(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => Color.Error,
        IssueSeverity.Warning => Color.Warning,
        _ => Color.Info,
    };

    private static string LevelClass(RunLevel level) => level switch
    {
        RunLevel.Error => "line error",
        RunLevel.Warning => "line warning",
        _ => "line",
    };
}
