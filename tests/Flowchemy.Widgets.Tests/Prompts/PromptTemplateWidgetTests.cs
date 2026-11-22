using Flowchemy.Core.Descriptors;
using Flowchemy.Core.Validation;
using Flowchemy.Core.Widgets;
using Flowchemy.TestKit;
using Flowchemy.Widgets.Prompts;

namespace Flowchemy.Widgets.Tests.Prompts;

public sealed class PromptTemplateWidgetTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Execute_LinkedInput_FillsTheInputPlaceholder()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w => w.Template = "Write a cheerful one-line hello to {input}.")
            .WithInput(w => w.Input, "World");

        await harness.ExecuteAsync(Token);

        Assert.Equal("Write a cheerful one-line hello to World.", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_SeveralLinkedInputs_JoinsThemWithABlankLine()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w => w.Template = "Notes:\n{input}")
            .WithInput(w => w.Input, "One")
            .WithInput(w => w.Input, "Two");

        await harness.ExecuteAsync(Token);

        Assert.Equal("Notes:\nOne\n\nTwo", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_Variables_FillTheirPlaceholders()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w =>
        {
            w.Template = "Tell {who} about {topic}.";
            w.Variables = new() { ["who"] = "Ada", ["topic"] = "engines" };
        });

        await harness.ExecuteAsync(Token);

        Assert.Equal("Tell Ada about engines.", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_DoubledBraces_GiveLiteralBracesAndOtherBracesStayAsTheyAre()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w => w.Template = "{{input}} is {input}; JSON: {\"a\": 1} and {{\"b\": 2}}")
            .WithInput(w => w.Input, "World");

        await harness.ExecuteAsync(Token);

        Assert.Equal("{input} is World; JSON: {\"a\": 1} and {\"b\": 2}", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_PlaceholderWithoutValue_StaysAsItIs()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w => w.Template = "Hello {name}!");

        await harness.ExecuteAsync(Token);

        Assert.Equal("Hello {name}!", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_InputPlaceholderButNothingLinked_FailsWithAWayToFixIt()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w => w.Template = "Hello {input}");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("The template uses {input}, but nothing is linked to Input.", exception.Message);
        Assert.Equal("Link a widget to Input, or remove {input} from the template.", exception.Recommendation);
    }

    [Fact]
    public async Task Execute_InputVariableAndNothingLinked_UsesTheVariable()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w =>
        {
            w.Template = "Hello {input}";
            w.Variables = new() { ["input"] = "Ada" };
        });

        await harness.ExecuteAsync(Token);

        Assert.Equal("Hello Ada", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_LinkedInputAndInputVariable_PrefersTheLink()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w =>
        {
            w.Template = "Hello {input}";
            w.Variables = new() { ["input"] = "Ada" };
        }).WithInput(w => w.Input, "World");

        await harness.ExecuteAsync(Token);

        Assert.Equal("Hello World", harness.Output(w => w.Prompt));
    }

    [Fact]
    public async Task Execute_NoTemplate_FailsAsRequired()
    {
        var exception = await Assert.ThrowsAsync<WidgetException>(() => new WidgetTestHarness<PromptTemplateWidget>().ExecuteAsync(Token));

        Assert.Equal("\"Template\" is required.", exception.Message);
    }

    [Fact]
    public async Task Execute_Cancelled_Throws()
    {
        var harness = new WidgetTestHarness<PromptTemplateWidget>(w => w.Template = "Hi");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.ExecuteAsync(new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Validate_PlaceholdersWithoutValues_WarnOncePerName()
    {
        var widget = new PromptTemplateWidget { Template = "{who} met {topic}, {who} and {input}", Variables = new() { ["topic"] = "x" } };

        var issue = Assert.Single(widget.Validate());

        Assert.Equal(IssueCodes.PlaceholderWithoutValue, issue.Code);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal("template", issue.Path);
        Assert.Equal("The placeholder {who} has no value.", issue.Message);
        Assert.Equal("Add \"who\" under Variables, or remove it from the template.", issue.Recommendation);
    }

    [Fact]
    public void Validate_BracesThatAreNotPlaceholders_FindNothing()
    {
        var widget = new PromptTemplateWidget { Template = "{{escaped}} { spaced } {\"json\": true} {input}" };

        Assert.Empty(widget.Validate());
    }

    [Fact]
    public void Widget_WithTemplateAndVariables_RoundTripsThroughJson() =>
        WidgetAssert.RoundTrips<PromptTemplateWidget>(w =>
        {
            w.Template = "Hi {name}\n{input}";
            w.Variables = new() { ["name"] = "Ada" };
        });

    [Fact]
    public void Descriptor_Always_HasAnOptionalMultipleInputAndAdvancedVariables()
    {
        var descriptor = WidgetDescriptor.Create<PromptTemplateWidget>();

        Assert.Equal(("flowchemy.prompt-template", "Prompt Template", "Prompts", "Notes"), (descriptor.TypeId, descriptor.Name, descriptor.Category, descriptor.Icon));
        var input = Assert.Single(descriptor.Inputs);
        Assert.Equal(("input", "text", false, true), (input.Id, input.DataType, input.Required, input.Multiple));
        Assert.Equal(("prompt", "text"), (descriptor.Outputs[0].Id, descriptor.Outputs[0].DataType));
        Assert.Collection(
            descriptor.Properties,
            template => Assert.Equal(("template", Editors.MultilineText, true, PropertyGroup.Basic), (template.Id, template.Editor, template.Required, template.Group)),
            variables => Assert.Equal(("variables", Editors.KeyValue, false, PropertyGroup.Advanced), (variables.Id, variables.Editor, variables.Required, variables.Group)));
    }
}
