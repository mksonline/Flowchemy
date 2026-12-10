# Widget guide

> How to build a Flowchemy widget. The samples are copied from the built-in widgets (`src/Flowchemy.Widgets`) and their tests; every change to them updates the samples here.

## 1. What a widget is
A widget is one .NET class that:
- appears in the widget panel under a **category**;
- has typed **input** and **output ports** that users link on the canvas;
- has **properties** that users set on the node card;
- does its work in `ExecuteCoreAsync`.

Everything else (panel entry, node card, property editors, link checks, serialization, validation, error handling) comes from the base class and the generated descriptor. No front-end code is needed.

## 2. Smallest example
The built-in Text Input (`src/Flowchemy.Widgets/Inputs/TextInputWidget.cs`):
```csharp
/// <summary>Provides a fixed piece of text typed by the user, such as the name in the Hello World workflow.</summary>
[Widget("flowchemy.text-input", "Text Input", "Inputs", Icon = "TextFields",
    Description = "A fixed piece of text typed by the user.")]
public sealed class TextInputWidget : WidgetBase
{
    /// <summary>The text, passed downstream.</summary>
    [Output("Text")]
    public Output<string> Text { get; } = new();

    /// <summary>The text to provide.</summary>
    [Property("Text", Editor = Editors.MultilineText, Required = true, Placeholder = "e.g. World")]
    public string Value { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        context.Set(Text, Value);
        return Task.CompletedTask;
    }
}
```
Two of its tests (`tests/Flowchemy.Widgets.Tests/Inputs/TextInputWidgetTests.cs`):
```csharp
public sealed class TextInputWidgetTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Execute_WithValue_EmitsValue()
    {
        var harness = new WidgetTestHarness<TextInputWidget>(w => w.Value = "Hello");

        await harness.RunAsync(Token);

        Assert.Equal("Hello", harness.Output(w => w.Text));
    }

    [Fact]
    public void Widget_WithValue_RoundTripsThroughJson() =>
        WidgetAssert.RoundTrips<TextInputWidget>(w => w.Value = "Hi");
}
```
`WidgetTestHarness` gives chat widgets the Echo client, and file widgets an in-memory store (`harness.Files`) and the plain-text parser. Engine and host tests can use the TestKit's fake widgets in `Flowchemy.TestKit.SampleWidgets` (`test.failing`, `test.refusing`, `test.waiting`).

## 3. Ports
- `[Input("Label")] public Input<T> Name { get; } = new();` with options `Required` (default true), `Multiple` (default false), `Description`.
- `[Output("Label")] public Output<T> Name { get; } = new();`
- The port id is the property name in camelCase (`Prompt` → `prompt`). Ids are part of the file format, so renaming a port is a breaking change (§7).
- Built-in data types: `text` (`string`) and `documents` (`IReadOnlyList<Document>`). Linking different types needs a registered converter; documents → text exists and joins the contents with a blank line, so a widget with a text input never sees documents. New types and converters are registered, never hard-coded (`ARCHITECTURE.md` §9).
- Read inputs with `context.Get(port)` (one value) or `context.GetAll(port)` (`Multiple = true`); write outputs with `context.Set(port, value)`; show a result to the user with `context.Publish(value, title)`.
- An input with several links gets their values as its **Combine** setting says (list, concatenate, merge by name, zip), so `GetAll` may return fewer values than there are links. Links to a named input ("+ input") also arrive through `context.GetNamed(port)`, as name and value pairs; the Prompt Template fills `{name}` placeholders from them: `foreach (var (name, value) in context.GetNamed(Input)) { values[name] = value; }`. In the harness: `.WithInput(w => w.Input, "who", "Ada")`.

## 4. Properties
- `[Property("Label")]` on a public get/set property. Its initial value is the default.
- Options: `Required`, `Description`, `Placeholder`, `Group = PropertyGroup.Advanced` (shown under "Additional parameters" in Expert view and as an Auto chip in Designer view), `Min`/`Max` for numbers, `Editor` to override the inferred editor, and `SendsToServer` for a text property whose value the widget sends to a server (only such a property may hold `$api:` references, and only its picker offers API keys).
- Editor by type: `string` → text · numbers → number · `bool` → toggle · `enum` → select · `CredentialRef` → credential picker · `FileRef` → file picker · `Dictionary<string, string>` → key/value table. Override with, for example, `Editor = Editors.MultilineText`. On a `string` property, `Editors.Expression` makes an Expression field for math and conditions (DEC-046) and `Editors.Store` a document store field holding `$store:Name`, with the path in a property of its own.
- **No secrets in properties.** Use a `CredentialRef`; the server resolves the secret at run time.
- The property id is the property name in camelCase; it's the key in the workflow JSON.

## 5. Doing the work
The built-in LLM Chat (`src/Flowchemy.Widgets/Models/LlmChatWidget.cs`); XML docs are omitted here for brevity, real widgets need them.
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
    public string Model { get; set; } = string.Empty;

    [Property("System prompt", Editor = Editors.MultilineText, Group = PropertyGroup.Advanced)]
    public string? SystemPrompt { get; set; }

    [Property("Temperature", Min = 0, Max = 2, Group = PropertyGroup.Advanced)]
    public double Temperature { get; set; } = 0.7;

    [Property("Max output tokens", Min = 1, Group = PropertyGroup.Advanced)]
    public int? MaxOutputTokens { get; set; }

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
```
- Services come from `context.Services`: `IChatClientProvider`, `IFileStore` and `DocumentParserRegistry`. Don't create `HttpClient`s or touch the file system. The chat client provider owns its clients, so don't dispose them.
- Pass `cancellationToken` to every async call.
- Expected failures throw `WidgetException` with a message and a recommendation, as the Document Loader does: `throw new WidgetException($"The file \"{File.Name}\" isn't in this project anymore.", "Upload it again, then pick it in the Document Loader.");`
- Unexpected exceptions are caught by `WidgetBase`. The user sees "LLM Chat failed unexpectedly (reference: …)"; the details stay in the server log.
- The engine owns the rest of a run (DEC-044): caching a step by its inputs and properties, the output-size quota, redacting secrets in previews, and the recommendations in the Step Inspector. A widget doesn't cache or redact by itself, and should give the same output for the same inputs and properties, or users turn off "Reuse cached steps" to see a new answer.
- A widget that holds something to release implements `IAsyncDisposable` or `IDisposable`; `WidgetBase.RunAsync` disposes it after every run, also after a failure or cancellation.

## 6. Validation
Attributes cover required inputs and properties and numeric ranges. Override `Validate()` for anything else, as the Prompt Template does (`src/Flowchemy.Widgets/Prompts/PromptTemplateWidget.cs`):
```csharp
public override IEnumerable<ValidationIssue> Validate() =>
    TemplateText.Placeholders(Template)
        .Where(name => name != InputPlaceholder && !Variables.ContainsKey(name))
        .Select(name => ValidationIssue.Warning(
                IssueCodes.PlaceholderWithoutValue,
                $"The placeholder {{{name}}} has no value.",
                $"Add \"{name}\" under Variables, or remove it from the template.")
            .AtPath("template"));
```
Issue paths are property ids; the engine places them under `widgets[i].properties.` (`docs/WORKFLOW_FORMAT.md` §4). For a "Did you mean …?" hint, use `Suggestions.Closest(value, candidates)`.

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
| `flowchemy.text-input` | Text Input | Inputs | none | `text`: text | It 1 |
| `flowchemy.document-loader` | Document Loader | Loaders | none | `documents`: documents | It 1 |
| `flowchemy.prompt-template` | Prompt Template | Prompts | `input`: text, multiple, optional | `prompt`: text | It 1 |
| `flowchemy.llm-chat` | LLM Chat | Models | `prompt`: text | `response`: text | It 1 |
| `flowchemy.text-output` | Text Output | Outputs | `text`: text | none (publishes a result) | It 1 |

- **Document Loader** reads one uploaded file into one document, with the `IDocumentParser` registered for its extension (`.md` and `.txt` today). A missing file or an unsupported type fails with a recommendation.
- **Prompt Template:**
  - `{input}` is the linked text; several links are joined by a blank line.
  - `{name}` comes from `variables`. A placeholder without a value stays as written, and FCH3006 warns about it.
  - `{{` and `}}` give literal braces. Any other brace is plain text, so JSON in a prompt needs no escaping.
  - The run fails if the template uses `{input}` but nothing is linked, unless a variable named `input` provides it.
- **LLM Chat** keeps `systemPrompt`, `temperature` (0–2, default 0.7) and `maxOutputTokens` under "Additional parameters".
