using Bunit;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Tests.TestDoubles;
using MudBlazor;
using MudBlazor.Extensions;

namespace Flowchemy.Web.Client.Tests;

/// <summary>The router: pages for signed-in users, the sign-in page for everyone else, and the not-found page.</summary>
public sealed class RoutesTests : ClientTestContext
{
    [Fact]
    public void Root_SignedIn_ShowsTheProjectsInTheShell()
    {
        var cut = Render<Routes>();

        Assert.Contains("No projects yet.", cut.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll(".mud-nav-link"));
    }

    [Fact]
    public void Preferences_FromTheServer_StartTheAppInThatTheme()
    {
        var cut = Render<Routes>(parameters => parameters.Add(routes => routes.Preferences, PreferencesDto.Default with { Theme = ThemeMode.Dark }));

        Assert.True(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode));
        Assert.Equal(ThemeMode.Dark, Preferences.Current.Theme);
    }

    [Fact]
    public void Page_SignedOut_LoadsTheSignInPageWithTheWayBack()
    {
        Authorization.SetNotAuthorized();
        Navigation.NavigateTo("credentials");

        Render<Routes>();

        var navigation = Navigation.History.First();
        Assert.EndsWith("account/login?ReturnUrl=%2Fcredentials", navigation.Uri, StringComparison.Ordinal);
        Assert.True(navigation.Options.ForceLoad);
    }

    [Fact]
    public void UnknownAddress_ShowsTheNotFoundPage()
    {
        Navigation.NavigateTo("no-such-page");

        var cut = Render<Routes>();

        Assert.Contains("There's nothing at this address.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void NavigateToSignIn_NoNavigationManager_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SignInNavigation.NavigateToSignIn(null!));
    }
}
