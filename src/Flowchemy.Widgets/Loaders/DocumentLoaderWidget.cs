using Flowchemy.Core.Data;
using Flowchemy.Core.Services;
using Flowchemy.Core.Widgets;
using Microsoft.Extensions.DependencyInjection;

namespace Flowchemy.Widgets.Loaders;

/// <summary>
/// Loads a file uploaded to the project as a document, with the parser registered for its extension
/// (<see cref="DocumentParserRegistry"/>), so new formats need no change here.
/// </summary>
[Widget("flowchemy.document-loader", "Document Loader", "Loaders", Icon = "Description",
    Description = "Loads an uploaded file as a document.")]
public sealed class DocumentLoaderWidget : WidgetBase
{
    /// <summary>The loaded document.</summary>
    [Output("Documents")]
    public Output<IReadOnlyList<Document>> Documents { get; } = new();

    /// <summary>The uploaded file to load.</summary>
    [Property("File", Required = true)]
    public FileRef File { get; set; }

    /// <inheritdoc />
    protected override async Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        var parsers = context.Services.GetRequiredService<DocumentParserRegistry>();
        var parser = parsers.Find(File.Name) ?? throw new WidgetException(
            $"Flowchemy can't read \"{File.Name}\".", $"Upload a file of one of these types instead: {string.Join(", ", parsers.Extensions)}.");

        await using var content = await OpenAsync(context.Services.GetRequiredService<IFileStore>(), cancellationToken);
        var document = await parser.ParseAsync(content, File.Name, cancellationToken);
        context.Set(Documents, [document]);
    }

    private async Task<Stream> OpenAsync(IFileStore files, CancellationToken cancellationToken)
    {
        try
        {
            return await files.OpenReadAsync(File, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            throw new WidgetException($"The file \"{File.Name}\" isn't in this project anymore.", "Upload it again, then pick it in the Document Loader.");
        }
    }
}
