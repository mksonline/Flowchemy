using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Layout;

/// <summary>
/// The shell (R1.24): a top bar with the navigation button, the light/dark switch and the settings menu (the account
/// and sign-out), the left navigation with every section (<see cref="AppSections"/>), and the page. The theme and the
/// MudBlazor hosts come from <see cref="FlowchemyProviders"/>.
/// </summary>
public sealed partial class MainLayout : IDisposable
{
    private static IReadOnlyList<AppSection> Sections => AppSections.All;

    [Inject]
    private UserPreferencesState Preferences { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private bool NavigationOpen { get; set; } = true;

    private bool IsDark => Preferences.Current.Theme == ThemeMode.Dark;

    /// <summary>Stops following preference changes.</summary>
    public void Dispose() => Preferences.Changed -= OnPreferencesChanged;

    /// <inheritdoc />
    protected override void OnInitialized() => Preferences.Changed += OnPreferencesChanged;

    private void OnPreferencesChanged() => _ = InvokeAsync(StateHasChanged);

    private void ToggleNavigation() => NavigationOpen = !NavigationOpen;

    // The theme changes at once; a failed save only means the next page load starts in the old theme.
    private async Task ToggleThemeAsync()
    {
        try
        {
            await Preferences.SaveAsync(new PreferencesChangeDto(Theme: IsDark ? ThemeMode.Light : ThemeMode.Dark), CancellationToken.None);
        }
        catch (ApiException exception) when (exception.Status == ApiException.Unauthorized)
        {
            Navigation.NavigateToSignIn();
        }
        catch (ApiException exception)
        {
            Snackbar.Add($"The theme changed, but it wasn't saved: {exception.Message}", Severity.Warning);
        }
    }
}
