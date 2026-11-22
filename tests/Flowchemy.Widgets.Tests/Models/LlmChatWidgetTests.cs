using Flowchemy.Core.Descriptors;
using Flowchemy.Core.Services;
using Flowchemy.Core.Widgets;
using Flowchemy.TestKit;
using Flowchemy.Widgets.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Flowchemy.Widgets.Tests.Models;

public sealed class LlmChatWidgetTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Execute_EchoCredential_RepliesWithTheEcho()
    {
        var harness = new WidgetTestHarness<LlmChatWidget>(Configure).WithInput(w => w.Prompt, "Hello");

        await harness.ExecuteAsync(Token);

        Assert.Equal("ECHO: Hello", harness.Output(w => w.Response));
        Assert.Equal(new CredentialRef("Echo"), Assert.Single(harness.ChatClients.Requests));
    }

    [Fact]
    public async Task Execute_EverySetting_IsSentToTheModel()
    {
        var client = new RecordingChatClient();
        var harness = new WidgetTestHarness<LlmChatWidget>(
            w =>
            {
                w.Credential = new CredentialRef("Local Ollama");
                w.Model = "llama3.2";
                w.SystemPrompt = "Be brief.";
                w.Temperature = 0.2;
                w.MaxOutputTokens = 50;
            },
            services => services.AddSingleton<IChatClientProvider>(new FakeChatClientProvider(_ => client)))
            .WithInput(w => w.Prompt, "Hello");

        await harness.ExecuteAsync(Token);

        Assert.Equal("OK", harness.Output(w => w.Response));
        Assert.Collection(
            client.Messages,
            message => Assert.Equal((ChatRole.System, "Be brief."), (message.Role, message.Text)),
            message => Assert.Equal((ChatRole.User, "Hello"), (message.Role, message.Text)));
        Assert.Equal("llama3.2", client.Options!.ModelId);
        Assert.Equal(0.2f, client.Options.Temperature);
        Assert.Equal(50, client.Options.MaxOutputTokens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Execute_NoSystemPrompt_SendsOnlyThePromptWithTheDefaults(string? systemPrompt)
    {
        var client = new RecordingChatClient();
        var harness = new WidgetTestHarness<LlmChatWidget>(
            w =>
            {
                Configure(w);
                w.SystemPrompt = systemPrompt;
            },
            services => services.AddSingleton<IChatClientProvider>(new FakeChatClientProvider(_ => client)))
            .WithInput(w => w.Prompt, "Hello");

        await harness.ExecuteAsync(Token);

        Assert.Equal(ChatRole.User, Assert.Single(client.Messages).Role);
        Assert.Equal(0.7f, client.Options!.Temperature);
        Assert.Null(client.Options.MaxOutputTokens);
    }

    [Fact]
    public async Task Execute_ProviderRefusesTheCredential_FailsWithItsMessage()
    {
        var harness = new WidgetTestHarness<LlmChatWidget>(
            Configure,
            services => services.AddSingleton<IChatClientProvider>(new FakeChatClientProvider(
                credential => throw new WidgetException($"No credential is named \"{credential.Name}\".", "Create it under Credentials."))))
            .WithInput(w => w.Prompt, "Hello");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("No credential is named \"Echo\".", exception.Message);
        Assert.Equal("Create it under Credentials.", exception.Recommendation);
    }

    [Fact]
    public async Task Execute_NoPromptLinked_FailsAsAMissingInput()
    {
        var exception = await Assert.ThrowsAsync<WidgetException>(() => new WidgetTestHarness<LlmChatWidget>(Configure).ExecuteAsync(Token));

        Assert.Equal("The input \"Prompt\" has no value.", exception.Message);
    }

    [Fact]
    public async Task Execute_NoModel_FailsAsRequired()
    {
        var harness = new WidgetTestHarness<LlmChatWidget>(w => w.Credential = new CredentialRef("Echo")).WithInput(w => w.Prompt, "Hello");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("\"Model\" is required.", exception.Message);
    }

    [Fact]
    public async Task Execute_TemperatureOutOfRange_FailsWithTheRange()
    {
        var harness = new WidgetTestHarness<LlmChatWidget>(w =>
        {
            Configure(w);
            w.Temperature = 3;
        }).WithInput(w => w.Prompt, "Hello");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("\"Temperature\" must be a number from 0 to 2.", exception.Message);
    }

    [Fact]
    public async Task Execute_Cancelled_Throws()
    {
        var harness = new WidgetTestHarness<LlmChatWidget>(Configure).WithInput(w => w.Prompt, "Hello");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.ExecuteAsync(new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Widget_WithEverySetting_RoundTripsThroughJson() =>
        WidgetAssert.RoundTrips<LlmChatWidget>(w =>
        {
            w.Credential = new CredentialRef("Local Ollama");
            w.Model = "llama3.2";
            w.SystemPrompt = "Be brief.";
            w.Temperature = 1.5;
            w.MaxOutputTokens = 256;
        });

    [Fact]
    public void Descriptor_Always_KeepsTheTuningUnderAdditionalParameters()
    {
        var descriptor = WidgetDescriptor.Create<LlmChatWidget>();

        Assert.Equal(("flowchemy.llm-chat", "LLM Chat", "Models", "SmartToy"), (descriptor.TypeId, descriptor.Name, descriptor.Category, descriptor.Icon));
        Assert.Equal(("prompt", "text", true), (descriptor.Inputs[0].Id, descriptor.Inputs[0].DataType, descriptor.Inputs[0].Required));
        Assert.Equal(("response", "text"), (descriptor.Outputs[0].Id, descriptor.Outputs[0].DataType));
        Assert.Equal(["credential", "model", "systemPrompt", "temperature", "maxOutputTokens"], descriptor.Properties.Select(property => property.Id));
        Assert.Equal(
            [PropertyGroup.Basic, PropertyGroup.Basic, PropertyGroup.Advanced, PropertyGroup.Advanced, PropertyGroup.Advanced],
            descriptor.Properties.Select(property => property.Group));
        Assert.Equal(Editors.Credential, descriptor.Properties[0].Editor);
        var temperature = descriptor.Properties[3];
        Assert.Equal(0, temperature.Min);
        Assert.Equal(2, temperature.Max);
        Assert.Equal(0.7, temperature.Default!.GetValue<double>());
    }

    private static void Configure(LlmChatWidget widget)
    {
        widget.Credential = new CredentialRef("Echo");
        widget.Model = "echo";
    }
}
