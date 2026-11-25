using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Tests.TestDoubles;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace Flowchemy.Web.Client.Tests;

/// <summary>The client's service registrations, which the browser and the server's prerendering share.</summary>
public sealed class ClientServiceCollectionExtensionsTests
{
    [Fact]
    public void AddFlowchemyClient_BaseAddress_RegistersTheTypedApiOverIt()
    {
        var services = new ServiceCollection();
        services.AddSingleton<AntiforgeryStateProvider>(new FakeAntiforgery(null));

        services.AddFlowchemyClient(new Uri("https://flowchemy.test/"));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<FlowchemyApi>(scope.ServiceProvider.GetRequiredService<IFlowchemyApi>());
        Assert.Equal(new Uri("https://flowchemy.test/"), scope.ServiceProvider.GetRequiredService<HttpClient>().BaseAddress);
    }

    [Fact]
    public void AddFlowchemyClient_NoServices_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ClientServiceCollectionExtensions.AddFlowchemyClient(null!, new Uri("https://flowchemy.test/")));
    }
}
