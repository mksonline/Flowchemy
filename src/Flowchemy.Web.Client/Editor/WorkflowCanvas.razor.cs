using Flowchemy.Core.Data;
using Flowchemy.Core.Model;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Flowchemy.Web.Client.Editor;

/// <summary>
/// The canvas adapter (DEC-004, R1.25, R1.28): renders the workflow's cards and links and hands pointer work to the
/// canvas module (<c>js/canvas.js</c>), which pans, zooms, moves cards and draws links without a render per pointer
/// move. It turns finished gestures into changes of <see cref="EditorModel"/>: a card dropped, a link dropped on a
/// port (refused with a hint when the types don't fit), a widget dropped from the panel. The rest of the editor knows
/// only the model, so the canvas can be replaced.
/// </summary>
public sealed partial class WorkflowCanvas : IAsyncDisposable
{
    /// <summary>The address of the canvas module, relative to the app.</summary>
    public const string ModulePath = "./js/canvas.js";

    private ElementReference _root;
    private IJSObjectReference? _module;
    private IJSObjectReference? _canvas;
    private DotNetObjectReference<WorkflowCanvas>? _self;
    private string? _selectedLink;
    private bool _locked;
    private bool _disposed;

    /// <summary>The editor's shared state.</summary>
    [CascadingParameter]
    public EditorSession Session { get; set; } = default!;

    /// <summary>Receives a hint for the user, such as why a link was refused.</summary>
    [Parameter]
    public EventCallback<string> OnHint { get; set; }

    /// <summary>Overlays drawn on the canvas, such as its buttons; mark them with the <c>canvas-overlay</c> class.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Gets whether card positions are locked.</summary>
    public bool Locked => _locked;

    private string RootClass => _locked ? "canvas locked" : "canvas";

    private EditorLink? SelectedLink => _selectedLink is null ? null : Session.Model.Links.FirstOrDefault(link => link.Key == _selectedLink);

    /// <summary>Zooms in or out around the middle of the canvas.</summary>
    /// <param name="factor">More than 1 zooms in.</param>
    /// <returns>A task that completes when done.</returns>
    public Task ZoomAsync(double factor) => CallAsync("zoomBy", factor);

    /// <summary>Fits every widget into view.</summary>
    /// <returns>A task that completes when done.</returns>
    public Task FitAsync() => CallAsync("fit");

    /// <summary>Locks or unlocks card positions (R1.25); panning and zooming still work.</summary>
    /// <param name="locked">Whether cards stay where they are.</param>
    /// <returns>A task that completes when done.</returns>
    public async Task SetLockedAsync(bool locked)
    {
        _locked = locked;
        await CallAsync("setLocked", locked);
        StateHasChanged();
    }

    /// <summary>Adds a widget in the middle of the visible canvas, as a click in the panel does (R1.26).</summary>
    /// <param name="typeId">The widget type.</param>
    /// <returns>A task that completes when the widget is added.</returns>
    public async Task AddAtCentreAsync(string typeId)
    {
        var centre = (_canvas is null ? null : await _canvas.InvokeAsync<CanvasPoint?>("centre")) ?? new CanvasPoint(450, 300);
        Add(typeId, centre.X - 150, centre.Y - 60);
    }

    /// <summary>Records a card moved by the canvas module.</summary>
    /// <param name="id">The widget id.</param>
    /// <param name="x">The new left edge.</param>
    /// <param name="y">The new top edge.</param>
    [JSInvokable]
    public void NodeMoved(string id, double x, double y) => Session.Model.MoveNode(id, x, y);

    /// <summary>Records the viewport after a pan or zoom; it is saved with the workflow but isn't a change.</summary>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <param name="zoom">The zoom factor.</param>
    [JSInvokable]
    public void ViewportChanged(double x, double y, double zoom) => Session.Model.Viewport = new Viewport(x, y, zoom);

    /// <summary>Links an output to the port it was dropped on, or explains why not.</summary>
    /// <param name="fromNode">The source widget.</param>
    /// <param name="fromPort">Its output port.</param>
    /// <param name="toNode">The target widget.</param>
    /// <param name="toPort">Its input port.</param>
    /// <param name="toName">The named input, or <see langword="null"/>.</param>
    /// <returns>A task that completes when done.</returns>
    [JSInvokable]
    public async Task LinkDropped(string fromNode, string fromPort, string toNode, string toPort, string? toName)
    {
        if (Session.Model.Connect(new PortAddress(fromNode, fromPort), new PortAddress(toNode, toPort), toName) is { } problem)
        {
            await OnHint.InvokeAsync(problem);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Session.Model.Changed -= Refresh;
        Session.Changed -= Refresh;
        try
        {
            if (_canvas is not null)
            {
                await _canvas.InvokeVoidAsync("dispose");
                await _canvas.DisposeAsync();
            }

            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The page is gone with its JavaScript.
        }

        _self?.Dispose();
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        Session.Model.Changed += Refresh;
        Session.Changed += Refresh;
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && RendererInfo.IsInteractive)
        {
            _self = DotNetObjectReference.Create(this);
            _module = await JS.InvokeAsync<IJSObjectReference>("import", ModulePath);
            var view = Session.Model.Viewport;
            _canvas = await _module.InvokeAsync<IJSObjectReference>("attach", _root, _self, new
            {
                x = view.X,
                y = view.Y,
                zoom = view.Zoom,
                grid = EditorModel.Grid,
                locked = _locked,
                compatible = Compatibility(),
            });
            if (_disposed)
            {
                await DisposeAsync();
            }
        }

        await CallAsync("refresh");
    }

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    // For each data type, the input types it may link to, so the module can mark targets while linking.
    private Dictionary<string, string[]> Compatibility()
    {
        var types = Session.Model.Catalog.SelectMany(widget => widget.Inputs.Concat(widget.Outputs)).Select(port => port.DataType).Distinct(StringComparer.Ordinal).ToList();
        return types.ToDictionary(from => from, from => types.Where(to => DataTypeRegistry.Default.CanLink(from, to)).ToArray(), StringComparer.Ordinal);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void Add(string typeId, double x, double y)
    {
        try
        {
            Session.Selected = Session.Model.AddNode(typeId, x, y).Id;
        }
        catch (InvalidOperationException exception)
        {
            _ = OnHint.InvokeAsync(exception.Message);
        }
    }

    private async Task DropAsync(DragEventArgs args)
    {
        if (Session.DraggedWidget is not { } typeId)
        {
            return;
        }

        Session.DraggedWidget = null;
        var point = (_canvas is null ? null : await _canvas.InvokeAsync<CanvasPoint?>("toWorld", args.ClientX, args.ClientY))
            ?? new CanvasPoint(args.OffsetX, args.OffsetY);
        Add(typeId, point.X - 150, point.Y - 20);
    }

    private void SelectLink(EditorLink link)
    {
        _selectedLink = link.Key;
        Session.Selected = null;
    }

    private void RemoveSelectedLink()
    {
        if (SelectedLink is { } link)
        {
            _selectedLink = null;
            Session.Model.RemoveLink(link);
        }
    }

    /// <summary>Removes the selected link or widget; the module calls it for Delete, unless a field has the focus.</summary>
    [JSInvokable]
    public void DeletePressed()
    {
        if (SelectedLink is not null)
        {
            RemoveSelectedLink();
        }
        else if (Session.Selected is { } id)
        {
            Session.Selected = null;
            Session.Model.RemoveNode(id);
        }
    }

    /// <summary>Clears the selection; the module calls it for a click on the background.</summary>
    [JSInvokable]
    public void BackgroundClicked()
    {
        _selectedLink = null;
        Session.Selected = null;
        StateHasChanged();
    }

    private async Task CallAsync(string method, params object?[] args)
    {
        if (_canvas is not null && !_disposed)
        {
            try
            {
                await _canvas.InvokeVoidAsync(method, args);
            }
            catch (JSDisconnectedException)
            {
                // The page is going away.
            }
        }
    }
}

/// <summary>A point in canvas coordinates, as the canvas module returns it.</summary>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
public sealed record CanvasPoint(double X, double Y);
