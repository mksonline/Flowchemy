using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Components;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// The base of every page (and dialog, such as <see cref="Components.ProjectFilesDialog"/>) that calls the Flowchemy
/// API. It loads the page's data only once the page runs in the
/// browser (the server prerenders a loading state), shows a failed call as <see cref="Error"/>, marks the page
/// <see cref="Busy"/> while a call runs, sends an expired session back to the sign-in page and cancels pending calls
/// when the page goes away. Pages implement <see cref="LoadAsync"/> and wrap their own calls in <see cref="RunAsync"/>.
/// </summary>
public abstract class ApiPageBase : ComponentBase, IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();

    /// <summary>The API client.</summary>
    [Inject]
    protected IFlowchemyApi Api { get; set; } = default!;

    /// <summary>Navigation, to send an expired session to the sign-in page.</summary>
    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    /// <summary>The message of the last failed call, or <see langword="null"/> after a call that worked.</summary>
    protected string? Error { get; set; }

    /// <summary>Whether a call is running; pages disable their buttons meanwhile so nothing is sent twice.</summary>
    protected bool Busy { get; private set; }

    /// <summary>Cancelled when the page goes away; pass it to every API call.</summary>
    protected CancellationToken PageToken { get; }

    /// <summary>Creates the page.</summary>
    protected ApiPageBase() => PageToken = _cancellation.Token;

    /// <summary>Cancels the page's pending calls.</summary>
    public void Dispose()
    {
        // The source isn't disposed: calls still finishing may read the token after the page is gone.
        _cancellation.Cancel();
        GC.SuppressFinalize(this);
    }

    /// <summary>Loads the page's data in the browser whenever the page's parameters are set.</summary>
    /// <returns>A task that completes when the data is loaded or the load failed.</returns>
    protected override async Task OnParametersSetAsync()
    {
        if (RendererInfo.IsInteractive)
        {
            await RunAsync(LoadAsync);
        }
    }

    /// <summary>Loads the page's data. It runs only in the browser and inside <see cref="RunAsync"/>.</summary>
    /// <returns>A task that completes when the data is loaded.</returns>
    protected abstract Task LoadAsync();

    /// <summary>
    /// Runs API calls: clears <see cref="Error"/>, sets <see cref="Busy"/> meanwhile, turns a failed call into
    /// <see cref="Error"/> (through <see cref="MessageFor"/>), and loads the sign-in page when the session expired.
    /// </summary>
    /// <param name="action">The calls to run.</param>
    /// <returns>A task that completes when the calls are done or failed.</returns>
    protected async Task RunAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Error = null;
        Busy = true;

        // Show the busy state now: when a dialog came first, the event handler has already paused once, so Blazor would
        // not render again until the calls are done, and the buttons would look enabled meanwhile.
        StateHasChanged();
        try
        {
            await action();
        }
        catch (ApiException exception) when (exception.Status == ApiException.Unauthorized)
        {
            Navigation.NavigateToSignIn();
        }
        catch (ApiException exception)
        {
            Error = MessageFor(exception);
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
            // The page went away; nobody is left to show the result to.
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>The message to show for a failed call. Pages override it to explain statuses they know better.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns>The message; by default the server's.</returns>
    protected virtual string MessageFor(ApiException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Message;
    }
}
