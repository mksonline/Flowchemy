using Flowchemy.Core.Catalog;
using Flowchemy.Core.Runs;
using Flowchemy.Engine.Tests.SampleWidgets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static Flowchemy.Engine.Tests.Workflows;

namespace Flowchemy.Engine.Tests;

public sealed class EngineServiceCollectionExtensionsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AddFlowchemyEngine_Defaults_RegistersSingletonsAndAScopedRunner()
    {
        using var provider = new ServiceCollection().AddFlowchemyWidgets(typeof(WhoWidget).Assembly).AddFlowchemyEngine().BuildServiceProvider(validateScopes: true);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.NotSame(first.ServiceProvider.GetRequiredService<WorkflowRunner>(), second.ServiceProvider.GetRequiredService<WorkflowRunner>());
        Assert.Same(provider.GetRequiredService<WorkflowValidator>(), provider.GetRequiredService<WorkflowValidator>());
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
        Assert.Equal(new EngineOptions(), provider.GetRequiredService<EngineOptions>());
    }

    [Fact]
    public void AddFlowchemyEngine_ExistingClockAndOptions_KeepsThem()
    {
        var time = new FakeTimeProvider();
        var options = new EngineOptions { MaxWidgetsPerRun = 5 };

        using var provider = new ServiceCollection().AddSingleton<TimeProvider>(time).AddFlowchemyEngine(options).AddFlowchemyEngine().BuildServiceProvider();

        Assert.Same(time, provider.GetRequiredService<TimeProvider>());
        Assert.Same(options, provider.GetRequiredService<EngineOptions>());
    }

    [Fact]
    public async Task AddFlowchemyEngine_RunnerInAScope_GivesWidgetsTheScopesServices()
    {
        var services = new ServiceCollection()
            .AddFlowchemyWidgets(typeof(WhoWidget).Assembly)
            .AddFlowchemyEngine()
            .AddScoped(_ => new Uri("http://scoped.test"));
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<WorkflowRunner>();

        var events = new List<RunEvent>();
        await foreach (var runEvent in runner.RunAsync(Workflow([Node("me", "test.who")]), "workspace-9", Token))
        {
            events.Add(runEvent);
        }

        Assert.Equal("workspace-9/me http://scoped.test/", Assert.Single(events.OfType<ResultPublished>()).Value);
    }

    [Fact]
    public void AddFlowchemyEngine_NullServices_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => EngineServiceCollectionExtensions.AddFlowchemyEngine(null!));
    }
}
