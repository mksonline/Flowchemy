using Flowchemy.Core.Catalog;
using Flowchemy.Widgets.Inputs;

namespace Flowchemy.Widgets.Tests;

/// <summary>The built-in catalog matches the table in <c>docs/WIDGET_GUIDE.md</c> §11.</summary>
public sealed class BuiltInWidgetsTests
{
    [Fact]
    public void Catalog_WidgetsAssembly_HasTheFiveIterationOneWidgets()
    {
        var catalog = WidgetCatalog.FromAssemblies([typeof(TextInputWidget).Assembly]);

        Assert.Equal(
            [
                ("flowchemy.document-loader", "Document Loader", "Loaders"),
                ("flowchemy.llm-chat", "LLM Chat", "Models"),
                ("flowchemy.prompt-template", "Prompt Template", "Prompts"),
                ("flowchemy.text-input", "Text Input", "Inputs"),
                ("flowchemy.text-output", "Text Output", "Outputs"),
            ],
            catalog.Descriptors.Select(descriptor => (descriptor.TypeId, descriptor.Name, descriptor.Category)).OrderBy(widget => widget.TypeId, StringComparer.Ordinal));
        Assert.All(catalog.Descriptors, descriptor =>
        {
            Assert.Equal(1, descriptor.Version);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Icon));
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Description));
        });
    }
}
