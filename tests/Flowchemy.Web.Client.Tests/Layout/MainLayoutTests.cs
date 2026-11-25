using Bunit;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Layout;
using Flowchemy.Web.Client.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions;

namespace Flowchemy.Web.Client.Tests.Layout;

/// <summary>The shell (R1.24): navigation, the light/dark switch and the settings menu with the account and sign-out.</summary>
public sealed class MainLayoutTests : ClientTestContext
{
    [Fact]
    public void Render_Page_ShowsItInsideTheShell()
    {
        var cut = RenderLayout();

        Assert.Contains("page body", cut.Find(".mud-main-content").TextContent, StringComparison.Ordinal);
        Assert.Equal(["projects", "credentials"], cut.FindAll(".mud-nav-link").Select(link => link.GetAttribute("href")));
    }

    [Fact]
    public void SettingsMenu_Opened_ShowsTheUserAndASignOutFormWithItsToken()
    {
        var cut = RenderLayout();

        cut.Find("button[aria-label=Settings]").Click();

        Assert.Equal($"Signed in as {UserName}", cut.Find("#account").TextContent);
        var form = cut.Find("form");
        Assert.Equal(("account/logout", "post"), (form.GetAttribute("action"), form.GetAttribute("method")));
        Assert.Equal(AntiforgeryToken, form.QuerySelector($"input[name={FakeAntiforgery.FormFieldName}]")?.GetAttribute("value"));
    }

    [Fact]
    public void Render_SignedOut_HasNoThemeSwitchOrSettings()
    {
        Authorization.SetNotAuthorized();

        var cut = RenderLayout();

        Assert.Empty(cut.FindAll("#theme"));
        Assert.Empty(cut.FindAll("button[aria-label=Settings]"));
        Assert.DoesNotContain(UserName, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Theme_Default_IsLight()
    {
        var cut = RenderLayout();

        Assert.False(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode));
        Assert.Equal("Switch to the dark theme", cut.Find("#theme").GetAttribute("aria-label"));
    }

    [Fact]
    public void Theme_DarkPreference_StartsDark()
    {
        Preferences.Initialize(PreferencesDto.Default with { Theme = ThemeMode.Dark });

        var cut = RenderLayout();

        Assert.True(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode));
        Assert.Equal("Switch to the light theme", cut.Find("#theme").GetAttribute("aria-label"));
    }

    [Fact]
    public void Theme_Switched_GoesDarkAndSavesIt()
    {
        var cut = RenderLayout();

        cut.Find("#theme").Click();

        Assert.True(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode));
        Assert.Equal(ThemeMode.Dark, Assert.Single(Api.SavedPreferences).Theme);
    }

    [Fact]
    public void Theme_SwitchedBack_GoesLightAgain()
    {
        Preferences.Initialize(PreferencesDto.Default with { Theme = ThemeMode.Dark });
        var cut = RenderLayout();

        cut.Find("#theme").Click();

        Assert.False(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode));
        Assert.Equal(ThemeMode.Light, Assert.Single(Api.SavedPreferences).Theme);
    }

    [Fact]
    public void Theme_SaveFails_KeepsTheNewThemeAndWarns()
    {
        Api.FailWith(nameof(IFlowchemyApi.SavePreferencesAsync), new ApiException("Flowchemy can't reach the server.", ApiException.Unreachable));
        var cut = RenderLayout();

        cut.Find("#theme").Click();

        Assert.True(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode));
        var snackbar = Assert.Single(Services.GetRequiredService<ISnackbar>().ShownSnackbars);
        Assert.Equal("The theme changed, but it wasn't saved: Flowchemy can't reach the server.", snackbar.Message);
    }

    [Fact]
    public void Theme_SessionExpired_LoadsTheSignInPage()
    {
        Api.FailWith(nameof(IFlowchemyApi.SavePreferencesAsync), new ApiException("Unauthorized", ApiException.Unauthorized));
        var cut = RenderLayout();

        cut.Find("#theme").Click();

        Assert.Contains("account/login?ReturnUrl=", Navigation.History.First().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preferences_ChangedElsewhere_RenderTheNewTheme()
    {
        var cut = RenderLayout();

        await cut.InvokeAsync(() => Preferences.SaveAsync(new PreferencesChangeDto(Theme: ThemeMode.Dark), CancellationToken.None));

        cut.WaitForAssertion(() => Assert.True(cut.FindComponent<MudThemeProvider>().Instance.GetState(x => x.IsDarkMode)));
    }

    [Fact]
    public void Navigation_Toggled_HidesTheDrawerAndShowsItAgain()
    {
        var cut = RenderLayout();

        cut.Find("#menu").Click();
        Assert.Equal(("false", "Show the navigation"), (cut.Find("#menu").GetAttribute("aria-expanded"), cut.Find("#menu").GetAttribute("aria-label")));
        Assert.False(cut.FindComponent<MudDrawer>().Instance.GetState(x => x.Open));

        cut.Find("#menu").Click();
        Assert.True(cut.FindComponent<MudDrawer>().Instance.GetState(x => x.Open));
    }

    [Fact]
    public async Task Dispose_Layout_StopsFollowingPreferences()
    {
        var cut = RenderLayout();
        var renders = cut.RenderCount;

        cut.Instance.Dispose();
        await cut.InvokeAsync(() => Preferences.SaveAsync(new PreferencesChangeDto(Theme: ThemeMode.Dark), CancellationToken.None));

        Assert.Equal(renders, cut.RenderCount);
    }

    [Fact]
    public void Theme_UsesFlowchemysColoursInBothPalettesAndTheSystemFonts()
    {
        Assert.Equal("#5B3FD1", FlowchemyTheme.Theme.PaletteLight.Primary.ToString(MudBlazor.Utilities.MudColorOutputFormats.Hex).ToUpperInvariant());
        Assert.Equal("#9D8CF2", FlowchemyTheme.Theme.PaletteDark.Primary.ToString(MudBlazor.Utilities.MudColorOutputFormats.Hex).ToUpperInvariant());
        Assert.Equal("system-ui", FlowchemyTheme.Theme.Typography.Default.FontFamily![0]);
    }

    private IRenderedComponent<MainLayout> RenderLayout() =>
        Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, (RenderFragment)(builder => builder.AddContent(0, "page body"))));
}
