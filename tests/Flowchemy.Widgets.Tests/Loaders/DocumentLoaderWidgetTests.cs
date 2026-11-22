using Flowchemy.Core.Data;
using Flowchemy.Core.Descriptors;
using Flowchemy.Core.Widgets;
using Flowchemy.TestKit;
using Flowchemy.Widgets.Loaders;

namespace Flowchemy.Widgets.Tests.Loaders;

public sealed class DocumentLoaderWidgetTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Execute_MarkdownFile_EmitsItAsOneDocument()
    {
        var harness = new WidgetTestHarness<DocumentLoaderWidget>();
        harness.Widget.File = harness.Files.Add("notes.md", "# Notes\r\nHello");

        await harness.ExecuteAsync(Token);

        Assert.Equal(new Document("notes.md", "# Notes\nHello"), Assert.Single(harness.Output(w => w.Documents)!));
    }

    [Fact]
    public async Task Execute_UnsupportedFileType_FailsListingTheSupportedTypes()
    {
        var harness = new WidgetTestHarness<DocumentLoaderWidget>(w => w.File = new FileRef("file-1", "report.pdf"));

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("Flowchemy can't read \"report.pdf\".", exception.Message);
        Assert.Equal("Upload a file of one of these types instead: .md, .txt.", exception.Recommendation);
    }

    [Fact]
    public async Task Execute_FileNoLongerInTheProject_FailsWithAWayToFixIt()
    {
        var harness = new WidgetTestHarness<DocumentLoaderWidget>(w => w.File = new FileRef("gone", "old.md"));

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("The file \"old.md\" isn't in this project anymore.", exception.Message);
        Assert.Equal("Upload it again, then pick it in the Document Loader.", exception.Recommendation);
    }

    [Fact]
    public async Task Execute_NoFile_FailsAsRequired()
    {
        var exception = await Assert.ThrowsAsync<WidgetException>(() => new WidgetTestHarness<DocumentLoaderWidget>().ExecuteAsync(Token));

        Assert.Equal("\"File\" is required.", exception.Message);
    }

    [Fact]
    public async Task Execute_Cancelled_Throws()
    {
        var harness = new WidgetTestHarness<DocumentLoaderWidget>();
        harness.Widget.File = harness.Files.Add("notes.md", "# Notes");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.ExecuteAsync(new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Widget_WithFile_RoundTripsThroughJson() =>
        WidgetAssert.RoundTrips<DocumentLoaderWidget>(w => w.File = new FileRef("sample-md", "sample.md"));

    [Fact]
    public void Descriptor_Always_DescribesADocumentsSource()
    {
        var descriptor = WidgetDescriptor.Create<DocumentLoaderWidget>();

        Assert.Equal(("flowchemy.document-loader", "Document Loader", "Loaders", "Description"), (descriptor.TypeId, descriptor.Name, descriptor.Category, descriptor.Icon));
        Assert.Empty(descriptor.Inputs);
        Assert.Equal(("documents", "documents"), (descriptor.Outputs[0].Id, descriptor.Outputs[0].DataType));
        var file = Assert.Single(descriptor.Properties);
        Assert.Equal(("file", Editors.File, true), (file.Id, file.Editor, file.Required));
    }
}
