using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace Flowchemy.Web.Client.Tests.TestDoubles;

/// <summary>
/// A bUnit context set up like the browser: MudBlazor services with loose JavaScript interop, the fake API, a signed-in
/// user and the interactive WebAssembly renderer, so pages load their data as they do after prerendering.
/// </summary>
public abstract class ClientTestContext : BunitContext
{
    /// <summary>The signed-in user's name.</summary>
    public const string UserName = "ada@flowchemy.test";

    /// <summary>Sets up the context.</summary>
    protected ClientTestContext()
    {
        // Every service is registered before SetRendererInfo, which builds the service provider.
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton<IFlowchemyApi>(Api);
        Services.AddSingleton<AntiforgeryStateProvider>(new FakeAntiforgery(AntiforgeryToken));
        Authorization = AddAuthorization();
        Authorization.SetAuthorized(UserName);
        SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
    }

    /// <summary>The antiforgery token the server gave the page.</summary>
    public const string AntiforgeryToken = "token-1";

    /// <summary>The fake API the pages call.</summary>
    protected FakeFlowchemyApi Api { get; } = new();

    /// <summary>The signed-in state; tests can sign the user out.</summary>
    protected BunitAuthorizationContext Authorization { get; }

    /// <summary>bUnit's navigation manager, which records navigations.</summary>
    protected BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    /// <summary>The text field with the given id: MudBlazor puts the id on the input element.</summary>
    /// <typeparam name="T">The component under test.</typeparam>
    /// <param name="cut">The rendered component.</param>
    /// <param name="id">The id given to the MudBlazor field.</param>
    /// <returns>The input element.</returns>
    protected static IElement Field<T>(IRenderedComponent<T> cut, string id)
        where T : IComponent
    {
        ArgumentNullException.ThrowIfNull(cut);
        return cut.Find($"input#{id}, textarea#{id}, #{id} input");
    }
}
