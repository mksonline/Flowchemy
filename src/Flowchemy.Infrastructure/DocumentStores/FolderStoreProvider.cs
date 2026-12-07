using Flowchemy.Infrastructure.Data;
using Microsoft.Extensions.Options;

namespace Flowchemy.Infrastructure.DocumentStores;

/// <summary>
/// Local folders and mounted network shares (R1.40, Q20): a folder inside one of the administrator's roots. Every
/// name on the way from the root is checked: a symbolic link or junction is refused, so no store reaches outside its
/// root. Messages name paths inside the store only.
/// </summary>
/// <param name="roots">The roots the administrator allows.</param>
/// <param name="options">The document store settings.</param>
public sealed class FolderStoreProvider(DocumentStoreRoots roots, IOptions<DocumentStoreOptions> options) : DocumentStoreProvider(options)
{
    private static readonly EnumerationOptions Listing = new()
    {
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
    };

    // Finds one name in its folder, whatever its attributes, to learn its real name and attributes.
    private static readonly EnumerationOptions Exact = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        MatchType = MatchType.Simple,
    };

    /// <inheritdoc />
    public override bool Handles(DocumentStoreKind kind) => kind is DocumentStoreKind.Local or DocumentStoreKind.Network;

    /// <inheritdoc />
    protected override Task<StoreTestResult> TestCoreAsync(DocumentStore store, CancellationToken cancellationToken)
    {
        var directory = new DirectoryInfo(Resolve(store, store.Folder));
        if (!directory.Exists)
        {
            return Task.FromResult(new StoreTestResult(false, $"The folder {Shown(store.Folder)} doesn't exist in {store.Root}."));
        }

        try
        {
            _ = directory.EnumerateFileSystemInfos("*", Listing).FirstOrDefault();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return Task.FromResult(new StoreTestResult(false, "Flowchemy can't read the folder: the server account has no access."));
        }

        if (!store.CanAdd)
        {
            return Task.FromResult(new StoreTestResult(true, "The folder can be read."));
        }

        // A hidden probe, created only if absent and removed at once.
        var probe = Path.Join(directory.FullName, $".flowchemy-test-{Guid.NewGuid():N}");
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }

            File.Delete(probe);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return Task.FromResult(new StoreTestResult(false, "The folder can be read, but Flowchemy can't add files to it."));
        }

        return Task.FromResult(new StoreTestResult(true, "The folder can be read, and files can be added."));
    }

    /// <inheritdoc />
    protected override Task<IReadOnlyList<StoreEntry>> BrowseCoreAsync(DocumentStore store, string folder, CancellationToken cancellationToken)
    {
        var directory = new DirectoryInfo(Resolve(store, folder));
        if (!directory.Exists)
        {
            throw new DocumentStoreException(DocumentStoreError.NotFound, $"The folder {Shown(folder)} doesn't exist.");
        }

        try
        {
            IReadOnlyList<StoreEntry> entries = [.. directory.EnumerateFileSystemInfos("*", Listing)
                .Where(info => info.LinkTarget is null)
                .Take(MaxEntries * 4)
                .Select(info => info is FileInfo file
                    ? new StoreEntry(file.Name, file.Name, false, file.Length, file.LastWriteTimeUtc)
                    : new StoreEntry(info.Name, info.Name, true, null, info.LastWriteTimeUtc))];
            return Task.FromResult(entries);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            throw new DocumentStoreException(DocumentStoreError.Unavailable, "Flowchemy can't read the folder.");
        }
    }

    /// <inheritdoc />
    protected override Task<Stream> OpenReadCoreAsync(DocumentStore store, string path, CancellationToken cancellationToken)
    {
        var file = new FileInfo(Resolve(store, path));
        if (!file.Exists)
        {
            throw new DocumentStoreException(DocumentStoreError.NotFound, $"The file {Shown(path)} doesn't exist.");
        }

        if (file.Length > MaxFileBytes)
        {
            throw TooLarge(MaxFileBytes);
        }

        return Task.FromResult<Stream>(new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous));
    }

    /// <inheritdoc />
    protected override async Task AddCoreAsync(DocumentStore store, string path, Stream content, CancellationToken cancellationToken)
    {
        var target = Resolve(store, path);
        if (!Directory.Exists(Path.GetDirectoryName(target)))
        {
            throw new DocumentStoreException(DocumentStoreError.NotFound, "The file's folder doesn't exist; stores don't create folders.");
        }

        if (File.Exists(target) || Directory.Exists(target))
        {
            throw Exists(path);
        }

        await using var buffered = await BufferAsync(content, MaxFileBytes, cancellationToken).ConfigureAwait(false);
        FileStream output;
        try
        {
            output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        }
        catch (IOException) when (File.Exists(target))
        {
            throw Exists(path);
        }

        await using (output.ConfigureAwait(false))
        {
            await buffered.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        }
    }

    // The full path of a checked relative path: inside the root, and every name on the way that exists is its real
    // name (not a short 8.3 alias such as SECRET~1), visible (not hidden or system) and not a link. The root itself is
    // the administrator's choice and may be a link or a mount. A file swapped for a link after this check, or a hard
    // link, needs write access to the folder itself (SECURITY.md).
    private string Resolve(DocumentStore store, string relative)
    {
        var root = roots.Find(store.Root)
            ?? throw new DocumentStoreException(DocumentStoreError.Unavailable, $"The root \"{store.Root}\" is no longer allowed. Ask the administrator.");
        if (root.IsNetwork != (store.Kind == DocumentStoreKind.Network))
        {
            throw new DocumentStoreException(DocumentStoreError.Unavailable, $"The root \"{root.Name}\" no longer matches this kind of store. Ask the administrator.");
        }

        var current = root.FullPath;
        foreach (var name in StorePaths.Names(relative))
        {
            var parent = current;
            current = Path.Join(current, name);
            var real = Directory.Exists(parent) ? new DirectoryInfo(parent).EnumerateFileSystemInfos(name, Exact).FirstOrDefault() : null;
            if (real is null)
            {
                continue;
            }

            if (!string.Equals(real.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new DocumentStoreException(DocumentStoreError.NotAllowed, "Use the full name of each folder and file, not a short alias.");
            }

            if (real.LinkTarget is not null)
            {
                throw new DocumentStoreException(DocumentStoreError.NotAllowed, "Flowchemy doesn't follow links out of a folder.");
            }

            if ((real.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
            {
                throw new DocumentStoreException(DocumentStoreError.NotAllowed, "Hidden and system files and folders aren't offered.");
            }
        }

        var full = Path.GetFullPath(current);
        var rootPath = Path.TrimEndingDirectorySeparator(root.FullPath);
        var prefix = Path.EndsInDirectorySeparator(rootPath) ? rootPath : rootPath + Path.DirectorySeparatorChar;
        return string.Equals(full, rootPath, StringComparison.Ordinal) || full.StartsWith(prefix, StringComparison.Ordinal)
            ? full
            : throw new DocumentStoreException(DocumentStoreError.NotAllowed, "The path leaves the store.");
    }

    private static DocumentStoreException Exists(string path) =>
        new(DocumentStoreError.AlreadyExists, $"{Shown(path)} already exists; stores never overwrite a file.");

    private static string Shown(string path) => path.Length == 0 ? "/" : path;
}
