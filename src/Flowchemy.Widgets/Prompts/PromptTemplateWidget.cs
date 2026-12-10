using Flowchemy.Core.Validation;
using Flowchemy.Core.Widgets;

namespace Flowchemy.Widgets.Prompts;

/// <summary>
/// Builds a prompt from a template. <c>{input}</c> is the linked text (several links are joined by a blank line), other
/// <c>{name}</c> placeholders come from named inputs ("+ input") and then from <see cref="Variables"/>, and <c>{{</c>
/// and <c>}}</c> give literal braces.
/// </summary>
[Widget("flowchemy.prompt-template", "Prompt Template", "Prompts", Icon = "Notes",
    Description = "Fills a template with text and variables to build a prompt.")]
public sealed class PromptTemplateWidget : WidgetBase
{
    private const string InputPlaceholder = "input";

    /// <summary>The text for <c>{input}</c>; several links are joined by a blank line.</summary>
    [Input("Input", Required = false, Multiple = true)]
    public Input<string> Input { get; } = new();

    /// <summary>The filled template.</summary>
    [Output("Prompt")]
    public Output<string> Prompt { get; } = new();

    /// <summary>The template, for example <c>Write a cheerful one-line hello to {input}.</c></summary>
    [Property("Template", Editor = Editors.MultilineText, Required = true, Placeholder = "e.g. Write a cheerful one-line hello to {input}.")]
    public string Template { get; set; } = string.Empty;

    /// <summary>Values for the template's other placeholders, by name.</summary>
    [Property("Variables", Group = PropertyGroup.Advanced, Description = "Values for {name} placeholders other than {input}.")]
    public Dictionary<string, string> Variables { get; set; } = [];

    /// <inheritdoc />
    public override IEnumerable<ValidationIssue> Validate() =>
        TemplateText.Placeholders(Template)
            .Where(name => name != InputPlaceholder && !Variables.ContainsKey(name))
            .Select(name => ValidationIssue.Warning(
                    IssueCodes.PlaceholderWithoutValue,
                    $"The placeholder {{{name}}} has no value.",
                    $"Add \"{name}\" under Variables, or remove it from the template.")
                .AtPath("template"));

    /// <inheritdoc />
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>(Variables, StringComparer.Ordinal);
        foreach (var (name, value) in context.GetNamed(Input))
        {
            values[name] = value;
        }

        var inputs = context.GetAll(Input);
        if (inputs.Count > 0)
        {
            values[InputPlaceholder] = string.Join("\n\n", inputs);
        }
        else if (!values.ContainsKey(InputPlaceholder) && TemplateText.Placeholders(Template).Contains(InputPlaceholder))
        {
            throw new WidgetException("The template uses {input}, but nothing is linked to Input.", "Link a widget to Input, or remove {input} from the template.");
        }

        context.Set(Prompt, TemplateText.Fill(Template, values));
        return Task.CompletedTask;
    }
}
