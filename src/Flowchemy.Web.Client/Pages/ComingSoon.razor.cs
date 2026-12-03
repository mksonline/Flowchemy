using Flowchemy.Web.Client.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// The page of a section that a later milestone builds (owner decision Q11): Executions, Assistants, Marketplace,
/// Tools, Variables, API Keys and Document Stores. It says what the section will do and when, so the navigation is
/// complete today.
/// </summary>
public sealed partial class ComingSoon : IDisposable
{
    private ElementReference _title;
    private bool _focusTitle;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private AppSection? Section { get; set; }

    /// <summary>Stops following the address.</summary>
    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        Section = CurrentSection();
        Navigation.LocationChanged += OnLocationChanged;
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusTitle)
        {
            _focusTitle = false;
            await _title.FocusAsync();
        }
    }

    private AppSection? CurrentSection() => AppSections.Find(Navigation.ToBaseRelativePath(Navigation.Uri));

    // Going from one later section to another keeps this page, because the page type stays the same, so Blazor neither
    // sets its parameters again nor moves the focus. The page follows the address itself and focuses the new title, as
    // a change of page would. Addresses of other pages are left to the router, which replaces this page.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        if (CurrentSection() is not { Milestone: not null } section || section == Section)
        {
            return;
        }

        Section = section;
        _focusTitle = true;
        _ = InvokeAsync(StateHasChanged);
    }
}
