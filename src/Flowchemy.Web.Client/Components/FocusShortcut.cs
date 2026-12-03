using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Flowchemy.Web.Client.Components;

/// <summary>
/// Focuses an element when Ctrl (Cmd on a Mac) and a key are pressed anywhere on the page, such as Ctrl+F for the
/// project search (R1.13). It renders nothing and listens only while it is on the page and running in the browser;
/// the listening is done by the app's small keyboard module (<c>js/shortcuts.js</c>, DEC-035). <see cref="Key"/> and
/// <see cref="TargetId"/> are read once, when it starts listening.
/// </summary>
public sealed class FocusShortcut : ComponentBase, IAsyncDisposable
{
    /// <summary>The address of the keyboard module, relative to the app.</summary>
    public const string ModulePath = "./js/shortcuts.js";

    private IJSObjectReference? _module;
    private IJSObjectReference? _listener;
    private bool _disposed;

    /// <summary>The key pressed with Ctrl, such as <c>f</c>.</summary>
    [Parameter]
    public string Key { get; set; } = "f";

    /// <summary>The id of the element to focus.</summary>
    [Parameter]
    [EditorRequired]
    public string TargetId { get; set; } = string.Empty;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    /// <summary>Stops listening, now or, if the module is still starting, as soon as it has started.</summary>
    /// <returns>A task that completes when the listener is removed.</returns>
    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        await ReleaseAsync();
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || !RendererInfo.IsInteractive)
        {
            return;
        }

        _module = await JS.InvokeAsync<IJSObjectReference>("import", ModulePath);
        _listener = await _module.InvokeAsync<IJSObjectReference>("focusOnShortcut", Key, TargetId);
        if (_disposed)
        {
            // The page went away while the module started, so nothing removed the listener it has just added.
            await ReleaseAsync();
        }
    }

    // Removes the listener and lets go of the module; each is released once, however often this runs.
    private async Task ReleaseAsync()
    {
        var listener = _listener;
        var module = _module;
        _listener = null;
        _module = null;
        try
        {
            if (listener is not null)
            {
                await listener.InvokeVoidAsync("dispose");
                await listener.DisposeAsync();
            }

            if (module is not null)
            {
                await module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The page is gone with its JavaScript; there is nothing left to remove.
        }
    }
}
