# Widget guide

> How to build a Flowchemy widget. The samples show the **target API** (`ARCHITECTURE.md` §4). Iteration 1 replaces them with code copied from the real widgets, and every iteration keeps them in sync.

## 1. What a widget is
A widget is one .NET class that:
- appears in the widget panel under a **category**;
- has typed **input** and **output ports** that users link on the canvas;
- has **properties** that users set on the node card;
- does its work in `ExecuteCoreAsync`.

Everything else (panel entry, node card, property editors, link checks, serialization, validation, error handling) comes from the base class and the generated descriptor. No front-end code is needed.

## 2. Smallest example
```csharp
/// <summary>Provides a fixed piece of text to the workflow.</summary>
[Widget("flowchemy.text-input", "Text Input", "Inputs", Icon = "TextFields",
    Description = "A fixed piece of text typed by the user.")]
public sealed class TextInputWidget : WidgetBase
{
    /// <summary>The text passed downstream.</summary>
    [Output("Text")]
    public Output<string> Text { get; } = new();

    /// <summary>The text to provide.</summary>
    [Property("Text", Editor = Editors.MultilineText, Required = true)]
    public string Value { get; set; } = "World";

    /// <inheritdoc />
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        context.Set(Text, Value);
        return Task.CompletedTask;
    }
}
```
Its tests:
```csharp
public sealed class TextInputWidgetTests
{
    [Fact]
    public async Task Execute_WithValue_EmitsValue()
    {
        var harness = new WidgetTestHarness<TextInputWidget>(w => w.Value = "Hello");

        await harness.ExecuteAsync();

        Assert.Equal("Hello", harness.Output(w => w.Text));
    }

    [Fact]
    public void Widget_WithValue_RoundTripsThroughJson() =>
        WidgetAssert.RoundTrips<TextInputWidget>(w => w.Value = "Hi");
}
```

## 3. Ports
- `[Input("Label")] public Input<T> Name { get; } = new();` with options `Required` (default true), `Multiple` (default false), `Description`.
- `[Output("Label")] public Output<T> Name { get; } = new();`
- The port id is the property name in camelCase (`Prompt` → `prompt`). Ids are part of the file format, so renaming a port is a breaking change (§7).
- Built-in data types: `text` (`string`) and `documents` (`IReadOnlyList<Document>`). Linking different types needs a registered converter (documents → text exists). New types and converters are registered, never hard-coded (`ARCHITECTURE.md` §9).
- Read inputs with `context.Get(port)` (one value) or `context.GetAll(port)` (`Multiple = true`); write outputs with `context.Set(port, value)`; show a result to the user with `context.Publish(value, title)`.

## 4. Properties
- `[Property("Label")]` on a public get/set property. Its initial value is the default.
- Options: `Required`, `Description`, `Placeholder`, `Group = PropertyGroup.Advanced` (shown under "Additional parameters"), `Min`/`Max` for numbers, `Editor` to override the inferred editor.
- Editor by type: `string` → text · numbers → number · `bool` → toggle · `enum` → select · `CredentialRef` → credential picker · `FileRef` → file picker · `Dictionary<string, string>` → key/value table. Override with, for example, `Editor = Editors.MultilineText`.
- **No secrets in properties.** Use a `CredentialRef`; the server resolves the secret at run time.
- The property id is the property name in camelCase; it's the key in the workflow JSON.

## 5. Doing the work
XML docs are omitted here for brevity; real widgets need them.
```csharp
[Widget("flowchemy.llm-chat", "LLM Chat", "Models", Icon = "SmartToy",
    Description = "Sends a prompt to a chat model and returns the reply.")]
public sealed class LlmChatWidget : WidgetBase
{
    [Input("Prompt")]
    public Input<string> Prompt { get; } = new();

    [Output("Response")]
    public Output<string> Response { get; } = new();

    [Property("Connection", Required = true)]
    public CredentialRef Credential { get; set; }

    [Property("Model", Required = true, Placeholder = "e.g. llama3.2")]
    public string Model { get; set; } = "";

    [Property("System prompt", Editor = Editors.MultilineText, Group = PropertyGroup.Advanced)]
    public string? SystemPrompt { get; set; }

    [Property("Temperature", Min = 0, Max = 2, Group = PropertyGroup.Advanced)]
    public double Temperature { get; set; } = 0.7;

    protected override async Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        var chat = await context.Services.GetRequiredService<IChatClientProvider>()
            .GetAsync(Credential, cancellationToken);

        List<ChatMessage> messages = [];
        if (!string.IsNullOrWhiteSpace(SystemPrompt))
        {
            messages.Add(new(ChatRole.System, SystemPrompt));
        }

        messages.Add(new(ChatRole.User, context.Get(Prompt)));

        var reply = await chat.GetResponseAsync(
            messages, new ChatOptions { ModelId = Model, Temperature = (float)Temperature }, cancellationToken);
        context.Set(Response, reply.Text);
    }
}
```
- Services come from `context.Services` (chat clients, file store, document parsers). Don't create `HttpClient`s or touch the file system.
- Pass `cancellationToken` to every async call.
- Expected failures: `throw new WidgetException("Model 'x' isn't available on this server.", "Pull it with 'ollama pull x' or choose another model.");`
- Unexpected exceptions are caught by `WidgetBase`. The user sees "LLM Chat failed unexpectedly (reference: …)"; the details stay in the server log.

## 6. Validation
Attributes cover required inputs and properties and numeric ranges. Override `Validate()` for anything else:
```csharp
public override IEnumerable<ValidationIssue> Validate()
{
    foreach (var name in TemplateText.Placeholders(Template).Except(["input", .. Variables.Keys]))
    {
        yield return ValidationIssue.Warning("FCH3006", $"Placeholder {{{name}}} has no value.",
            $"Add '{name}' under Variables, or remove it from the template.");
    }
}
```

## 7. Versions and migrations
- Bump `[Widget(..., Version = 2)]` when ports or properties change incompatibly (rename, removal, type change). Adding an optional port or property isn't breaking.
- Ship an `IWidgetMigration` that upgrades the node JSON from the previous version, plus a test that imports a saved fixture of the old version.

## 8. Categories and icons
- Built-in categories: Inputs, Loaders, Prompts, Models, Outputs. More will follow (Data, Transform, Documents, Presentations, Analysis…). Any string works; new categories appear in the panel automatically.
- `Icon` is a Material icon name as used by MudBlazor (`TextFields`, `Description`, `Notes`, `SmartToy`, `Output`).

## 9. Front-end extensions (optional)
- New property editor: a Blazor component registered under an editor key; widgets use it with `Editor = "<key>"`.
- Custom node look: a node renderer registered for a widget type.
- New output viewer: an output renderer registered for a data type.

The UI registry names are finalized in Iteration 1 · M4.

## 10. Checklist
- [ ] `[Widget]` with a stable type id, name, category, icon and description
- [ ] XML docs on the class, ports and properties
- [ ] No secrets in properties; services from the context; cancellation passed through
- [ ] Shared logic moved to the base class or a helper when another widget has it (rule of two)
- [ ] Tests: descriptor, JSON round-trip, happy path, expected failures, cancellation
- [ ] Row added to the catalog below

## 11. Built-in widget catalog
| Type id | Name | Category | Inputs | Outputs | Since |
|---|---|---|---|---|---|
| `flowchemy.text-input` | Text Input | Inputs | none | `text`: text | It 1 (planned) |
| `flowchemy.document-loader` | Document Loader | Loaders | none | `documents`: documents | It 1 (planned) |
| `flowchemy.prompt-template` | Prompt Template | Prompts | `input`: text, multiple, optional | `prompt`: text | It 1 (planned) |
| `flowchemy.llm-chat` | LLM Chat | Models | `prompt`: text | `response`: text | It 1 (planned) |
| `flowchemy.text-output` | Text Output | Outputs | `text`: text | none (publishes a result) | It 1 (planned) |
