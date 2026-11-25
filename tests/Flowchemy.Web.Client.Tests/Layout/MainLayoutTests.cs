using Bunit;
using Flowchemy.Web.Client.Layout;
using Flowchemy.Web.Client.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;

namespace Flowchemy.Web.Client.Tests.Layout;

/// <summary>The shell: navigation, the signed-in user and the sign-out form.</summary>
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
    public void Render_SignedIn_ShowsTheUserAndASignOutFormWithItsToken()
    {
        var cut = RenderLayout();

        Assert.Contains(UserName, cut.Find(".mud-appbar").TextContent, StringComparison.Ordinal);
        var form = cut.Find("form");
        Assert.Equal(("account/logout", "post"), (form.GetAttribute("action"), form.GetAttribute("method")));
        Assert.Equal(AntiforgeryToken, form.QuerySelector($"input[name={FakeAntiforgery.FormFieldName}]")?.GetAttribute("value"));
    }

    [Fact]
    public void Render_SignedOut_HasNoSignOutForm()
    {
        Authorization.SetNotAuthorized();

        var cut = RenderLayout();

        Assert.Empty(cut.FindAll("form"));
        Assert.DoesNotContain(UserName, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Theme_UsesFlowchemysColoursAndTheSystemFonts()
    {
        Assert.Equal("#5B3FD1", FlowchemyTheme.Theme.PaletteLight.Primary.ToString(MudBlazor.Utilities.MudColorOutputFormats.Hex).ToUpperInvariant());
        Assert.Equal("system-ui", FlowchemyTheme.Theme.Typography.Default.FontFamily![0]);
    }

    private IRenderedComponent<MainLayout> RenderLayout() =>
        Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, (RenderFragment)(builder => builder.AddContent(0, "page body"))));
}
