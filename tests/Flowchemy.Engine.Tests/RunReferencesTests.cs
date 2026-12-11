using System.Text.Json.Nodes;
using Flowchemy.Core.Runs;
using Flowchemy.Core.Validation;
using Microsoft.Extensions.DependencyInjection;
using static Flowchemy.Engine.Tests.Workflows;

namespace Flowchemy.Engine.Tests;

/// <summary>
/// The engine fills <c>$var:</c>, <c>$api:</c> and expressions before a widget runs (R1.45, R1.51): keys only reach the
/// properties that send to a server, never come back out, and a step that used one is never cached.
/// </summary>
public sealed class RunReferencesTests
{
    private const string KeyValue = "sk-live-0123456789";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RunAsync_StaticVariables_FillsThemInTextAndPairs()
    {
        var references = new FakeReferences { Variables = { ["Audience"] = "new hires", ["Tone"] = "friendly" } };
        var workflow = Workflow([Node("c", "test.call", new JsonObject
        {
            ["note"] = "For $var:audience",
            ["headers"] = new JsonObject { ["X-Tone"] = "$var:Tone" },
        })]);

        var events = await Harness(references).RunAsync(workflow, Token);

        Assert.Contains("c succeeded: text=https://api.example.com/v1|||For new hires|X-Tone=friendly", events.Select(EngineHarness.Describe));
    }

    [Fact]
    public async Task RunAsync_MissingVariable_FailsWithFch5004()
    {
        var workflow = Workflow([Node("c", "test.call", new JsonObject { ["note"] = "For $var:Nobody" })]);

        var events = await Harness(new FakeReferences()).RunAsync(workflow, Token);

        var issue = Assert.Single(events.OfType<IssueRaised>());
        Assert.Equal(IssueCodes.VariableNotFound, issue.Issue.Code);
        Assert.Contains("Nobody", Assert.Single(events.OfType<WidgetFailed>()).Message, StringComparison.Ordinal);
        Assert.Equal(RunStatus.Failed, events.OfType<RunCompleted>().Single().Status);
    }

    [Fact]
    public async Task RunAsync_RuntimeVariable_IsSetByOneStepAndReadByTheNext()
    {
        var workflow = Workflow(
            [
                Node("r", "test.remember", new JsonObject { ["name"] = "Count", ["value"] = "2 * 21" }),
                Node("c", "test.call", new JsonObject { ["note"] = "count=$var:Count" }),
            ],
            ("r.text", "c.in"));

        var events = await Harness(new FakeReferences()).RunAsync(workflow, Token);

        Assert.Equal(
            ["run of main started", "r started", "r succeeded: text=42", "c started", "c succeeded: text=https://api.example.com/v1|||count=42|", "c published text \"\": https://api.example.com/v1|||count=42|", "run Succeeded"],
            events.Select(EngineHarness.Describe));
    }

    [Fact]
    public async Task RunAsync_RuntimeValueWithAReference_IsRefused()
    {
        var workflow = Workflow([Node("r", "test.remember", new JsonObject { ["name"] = "Sneaky", ["value"] = "'$api:Key'" })]);

        var events = await Harness(new FakeReferences()).RunAsync(workflow, Token);

        Assert.Equal(RunStatus.Failed, events.OfType<RunCompleted>().Single().Status);
        Assert.Contains("$", Assert.Single(events.OfType<WidgetFailed>()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_ApiKeyInASendingProperty_SendsItToTheTargetHostAndRedactsIt()
    {
        var references = new FakeReferences { Keys = { ["OpenAI"] = KeyValue } };
        var workflow = Workflow([Node("c", "test.call", new JsonObject
        {
            ["url"] = "https://API.Example.com/v1/chat",
            ["token"] = "Bearer $api:OpenAI",
        })]);

        var events = await Harness(references).RunAsync(workflow, Token);

        var use = Assert.Single(references.Uses);
        Assert.Equal(("test.call", "token", "OpenAI", "api.example.com"), (use.WidgetType, use.Property, use.Name, use.TargetHost));
        var described = string.Join("\n", events.Select(EngineHarness.Describe));
        Assert.DoesNotContain(KeyValue, described, StringComparison.Ordinal);
        Assert.Contains("|Bearer [redacted]|", described, StringComparison.Ordinal);
        Assert.Equal(RunStatus.Succeeded, events.OfType<RunCompleted>().Single().Status);
    }

    [Fact]
    public async Task RunAsync_ApiKeyWithoutATargetHost_AsksWithNoHost()
    {
        var references = new FakeReferences { Keys = { ["Any"] = KeyValue } };
        var workflow = Workflow([Node("c", "test.call", new JsonObject { ["anywhere"] = "$api:Any" })]);

        await Harness(references).RunAsync(workflow, Token);

        Assert.Null(Assert.Single(references.Uses).TargetHost);
    }

    [Theory]
    [InlineData("note")]
    [InlineData("headers")]
    public async Task RunAsync_ApiKeyOutsideASendingProperty_FailsWithFch3008(string property)
    {
        var references = new FakeReferences { Keys = { ["OpenAI"] = KeyValue } };
        JsonNode value = property == "headers" ? new JsonObject { ["Authorization"] = "$api:OpenAI" } : "$api:OpenAI";
        var workflow = Workflow([Node("c", "test.call", new JsonObject { [property] = value })]);

        var events = await Harness(references).RunAsync(workflow, Token);

        // Caught when the workflow is analysed, before any widget starts.
        Assert.Contains(events.OfType<RunCompleted>().Single().Issues, issue => issue.Code == IssueCodes.ApiKeyNotAllowedHere);
        Assert.Empty(events.OfType<WidgetStarted>());
        Assert.Empty(references.Uses);
        Assert.Equal(RunStatus.Failed, events.OfType<RunCompleted>().Single().Status);
    }

    [Fact]
    public async Task RunAsync_ApiKeyRefused_FailsWithFch5006AndTheReason()
    {
        var references = new FakeReferences { Refusal = ApiKeyGrant.Refused("the key OpenAI may only go to api.openai.com.", "Use another key.") };
        var workflow = Workflow([Node("c", "test.call", new JsonObject { ["token"] = "$api:OpenAI" })]);

        var events = await Harness(references).RunAsync(workflow, Token);

        Assert.Equal(IssueCodes.ApiKeyRefused, Assert.Single(events.OfType<IssueRaised>()).Issue.Code);
        Assert.Contains("may only go to api.openai.com", Assert.Single(events.OfType<WidgetFailed>()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_ApiKeyMissing_FailsWithFch5005()
    {
        var workflow = Workflow([Node("c", "test.call", new JsonObject { ["token"] = "$api:Nobody" })]);

        var events = await Harness(new FakeReferences()).RunAsync(workflow, Token);

        Assert.Equal(IssueCodes.ApiKeyNotFound, Assert.Single(events.OfType<IssueRaised>()).Issue.Code);
    }

    [Fact]
    public async Task RunAsync_StepThatUsedAKey_IsNeverCached()
    {
        var references = new FakeReferences { Keys = { ["OpenAI"] = KeyValue } };
        var harness = Harness(references);
        var workflow = Workflow([Node("c", "test.call", new JsonObject { ["token"] = "$api:OpenAI" })]);
        var options = new RunOptions { UseCache = true };

        await harness.RunAsync(workflow, options, Token);
        var second = await harness.RunAsync(workflow, options, Token);

        Assert.False(Assert.Single(second.OfType<WidgetSucceeded>()).FromCache);
        Assert.Equal(2, references.Uses.Count);
    }

    [Fact]
    public async Task RunAsync_StepWithAVariableOnly_IsCachedForTheSameValue()
    {
        var references = new FakeReferences { Variables = { ["Audience"] = "new hires" } };
        var harness = Harness(references);
        var workflow = Workflow([Node("c", "test.call", new JsonObject { ["note"] = "$var:Audience" })]);
        var options = new RunOptions { UseCache = true };

        await harness.RunAsync(workflow, options, Token);
        var second = await harness.RunAsync(workflow, options, Token);
        references.Variables["Audience"] = "managers";
        var third = await harness.RunAsync(workflow, options, Token);

        Assert.True(Assert.Single(second.OfType<WidgetSucceeded>()).FromCache);
        Assert.False(Assert.Single(third.OfType<WidgetSucceeded>()).FromCache);
    }

    [Theory]
    [InlineData("assistant", "Local")]
    [InlineData("credential", "Ollama")]
    public async Task RunAsync_NamedSettingsEdited_StepIsNotReusedFromTheCache(string property, string name)
    {
        var references = new FakeReferences { Stamps = { [$"{property}:{name}"] = "1" } };
        var harness = Harness(references);
        var workflow = Workflow([Node("a", "test.assisted", new JsonObject { [property] = name })]);
        var options = new RunOptions { UseCache = true };

        await harness.RunAsync(workflow, options, Token);
        var second = await harness.RunAsync(workflow, options, Token);
        references.Stamps[$"{property}:{name}"] = "2";
        var third = await harness.RunAsync(workflow, options, Token);

        Assert.True(Assert.Single(second.OfType<WidgetSucceeded>()).FromCache);
        Assert.False(Assert.Single(third.OfType<WidgetSucceeded>()).FromCache);
    }

    [Fact]
    public async Task RunAsync_InvalidExpression_FailsBeforeTheRunWithFch3007()
    {
        var workflow = Workflow([Node("r", "test.remember", new JsonObject { ["value"] = "1 +" })]);

        var events = await Harness(new FakeReferences()).RunAsync(workflow, Token);

        Assert.Contains(events.OfType<RunCompleted>().Single().Issues, issue => issue.Code == IssueCodes.InvalidExpression);
        Assert.Empty(events.OfType<WidgetStarted>());
    }

    [Fact]
    public async Task RunAsync_ProjectTimeoutBelowTheServers_UsesItAndPointsToTheConfiguration()
    {
        var harness = Harness(new FakeReferences(), new EngineOptions { WidgetTimeoutSeconds = 120 });
        await using var events = harness.Runner.RunAsync(
            Workflow([Node("w", "test.waiting")]), EngineHarness.WorkspaceId, new RunOptions { WidgetTimeoutSeconds = 5 }, Token).GetAsyncEnumerator(Token);
        Assert.True(await events.MoveNextAsync());
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        harness.Time.Advance(TimeSpan.FromSeconds(5));

        Assert.True(await next);
        var failed = Assert.IsType<WidgetFailed>(events.Current);
        Assert.Equal("Waiting didn't finish within 5 seconds.", failed.Message);
        Assert.Contains("project's Configuration", failed.Recommendation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_ProjectTimeoutAboveTheServers_KeepsTheServers()
    {
        var harness = Harness(new FakeReferences(), new EngineOptions { WidgetTimeoutSeconds = 10 });
        await using var events = harness.Runner.RunAsync(
            Workflow([Node("w", "test.waiting")]), EngineHarness.WorkspaceId, new RunOptions { WidgetTimeoutSeconds = 3600 }, Token).GetAsyncEnumerator(Token);
        Assert.True(await events.MoveNextAsync());
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        harness.Time.Advance(TimeSpan.FromSeconds(10));

        Assert.True(await next);
        Assert.Equal("Waiting didn't finish within 10 seconds.", Assert.IsType<WidgetFailed>(events.Current).Message);
    }

    private static EngineHarness Harness(FakeReferences references, EngineOptions? options = null)
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(time)
            .AddSingleton<IWorkspaceReferences>(references)
            .BuildServiceProvider();
        return new EngineHarness(options, services: services, time: time);
    }

    private sealed class FakeReferences : IWorkspaceReferences
    {
        public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public ApiKeyGrant? Refusal { get; init; }

        public List<ApiKeyUse> Uses { get; } = [];

        public Dictionary<string, string> Stamps { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlyDictionary<string, string>> GetVariablesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Variables, StringComparer.OrdinalIgnoreCase));

        public Task<ApiKeyGrant> UseApiKeyAsync(ApiKeyUse use, CancellationToken cancellationToken)
        {
            Uses.Add(use);
            return Task.FromResult(Refusal ?? (Keys.TryGetValue(use.Name, out var value) ? ApiKeyGrant.Granted(value) : ApiKeyGrant.Missing(use.Name)));
        }

        public Task<string?> GetSettingsStampAsync(string editor, string name, CancellationToken cancellationToken) =>
            Task.FromResult(Stamps.GetValueOrDefault($"{editor}:{name}"));
    }
}
