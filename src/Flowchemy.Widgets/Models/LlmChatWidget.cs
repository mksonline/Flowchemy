using Flowchemy.Core.Services;
using Flowchemy.Core.Widgets;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Flowchemy.Widgets.Models;

/// <summary>
/// Sends a prompt to a chat model and returns the reply. The model server is reached through a credential, so the widget
/// never handles secrets: a local Ollama, an OpenAI-compatible endpoint, or the offline Echo model.
/// </summary>
[Widget("flowchemy.llm-chat", "LLM Chat", "Models", Icon = "SmartToy",
    Description = "Sends a prompt to a chat model and returns the reply.")]
public sealed class LlmChatWidget : WidgetBase
{
    /// <summary>The prompt to send.</summary>
    [Input("Prompt")]
    public Input<string> Prompt { get; } = new();

    /// <summary>The model's reply.</summary>
    [Output("Response")]
    public Output<string> Response { get; } = new();

    /// <summary>The credential that connects to the model server.</summary>
    [Property("Connection", Required = true)]
    public CredentialRef Credential { get; set; }

    /// <summary>The model to use, for example <c>llama3.2</c>.</summary>
    [Property("Model", Required = true, Placeholder = "e.g. llama3.2")]
    public string Model { get; set; } = string.Empty;

    /// <summary>Instructions sent before the prompt, if any.</summary>
    [Property("System prompt", Editor = Editors.MultilineText, Group = PropertyGroup.Advanced)]
    public string? SystemPrompt { get; set; }

    /// <summary>How varied the reply is, from 0 (most predictable) to 2 (most varied).</summary>
    [Property("Temperature", Min = 0, Max = 2, Group = PropertyGroup.Advanced)]
    public double Temperature { get; set; } = 0.7;

    /// <summary>The longest reply to generate, in tokens; the model's own limit when empty.</summary>
    [Property("Max output tokens", Min = 1, Group = PropertyGroup.Advanced)]
    public int? MaxOutputTokens { get; set; }

    /// <inheritdoc />
    protected override async Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        var chat = await context.Services.GetRequiredService<IChatClientProvider>().GetAsync(Credential, cancellationToken);

        List<ChatMessage> messages = [];
        if (!string.IsNullOrWhiteSpace(SystemPrompt))
        {
            messages.Add(new ChatMessage(ChatRole.System, SystemPrompt));
        }

        messages.Add(new ChatMessage(ChatRole.User, context.Get(Prompt)));
        var options = new ChatOptions { ModelId = Model, Temperature = (float)Temperature, MaxOutputTokens = MaxOutputTokens };
        var reply = await chat.GetResponseAsync(messages, options, cancellationToken);
        context.Set(Response, reply.Text);
    }
}
