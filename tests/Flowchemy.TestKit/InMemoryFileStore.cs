using System.Text;
using Flowchemy.Core.Services;
using Flowchemy.Core.Widgets;

namespace Flowchemy.TestKit;

/// <summary>A file store that keeps files in memory, for widget tests.</summary>
public sealed class InMemoryFileStore : IFileStore
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    /// <summary>Stores a text file and returns its reference.</summary>
    /// <param name="name">The file name, for example <c>sample.md</c>.</param>
    /// <param name="content">The file's text, stored as UTF-8.</param>
    /// <returns>The reference to put in a widget's file property.</returns>
    public FileRef Add(string name, string content)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(content);
        var file = new FileRef($"file-{_files.Count + 1}", name);
        _files.Add(file.Id, Encoding.UTF8.GetBytes(content));
        return file;
    }

    /// <inheritdoc />
    public Task<Stream> OpenReadAsync(FileRef file, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return !file.IsEmpty && _files.TryGetValue(file.Id, out var bytes)
            ? Task.FromResult<Stream>(new MemoryStream(bytes, writable: false))
            : throw new FileNotFoundException($"No file has the id \"{file.Id}\".", file.Name);
    }
}
