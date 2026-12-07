using System.Globalization;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Pages;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Components;

/// <summary>
/// Browses a document store (R1.40): its files of the store's types and, when the store includes them, its subfolders,
/// which open on a click. <c>Test</c> checks that the store works as set up. Open it with <see cref="ShowAsync"/>.
/// </summary>
public sealed partial class StoreBrowseDialog : ApiPageBase
{
    /// <summary>The store to browse.</summary>
    [Parameter]
    [EditorRequired]
    public DocumentStoreDto Store { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    private string Path { get; set; } = string.Empty;

    private StoreBrowseDto? Listing { get; set; }

    private StoreTestDto? TestResult { get; set; }

    private string EmptyText => $"No {string.Join(", ", Store.FileTypes)} files{(Store.IncludeSubfolders ? " or folders" : null)} here.";

    /// <summary>Opens the dialog for a store and waits until it is closed.</summary>
    /// <param name="dialogs">The dialog service.</param>
    /// <param name="store">The store.</param>
    /// <returns>A task that completes when the dialog closes.</returns>
    public static async Task ShowAsync(IDialogService dialogs, DocumentStoreDto store)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(store);
        var parameters = new DialogParameters<StoreBrowseDialog> { { dialog => dialog.Store, store } };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var reference = await dialogs.ShowAsync<StoreBrowseDialog>($"Browse {store.Name}", parameters, options);
        await reference.Result;
    }

    /// <summary>A file size in words, such as <c>12.5 KB</c>.</summary>
    /// <param name="bytes">The size in bytes, or <see langword="null"/>.</param>
    /// <returns>The size, or empty when unknown.</returns>
    public static string SizeText(long? bytes) => bytes switch
    {
        null => string.Empty,
        < 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes} B"),
        < 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024):0.#} MB"),
    };

    /// <inheritdoc />
    protected override Task LoadAsync() => ListAsync(string.Empty);

    private Task OpenAsync(StoreEntryDto folder) => RunAsync(() => ListAsync(folder.Path));

    private Task UpAsync() => RunAsync(() => ListAsync(Path.Contains('/', StringComparison.Ordinal) ? Path[..Path.LastIndexOf('/')] : string.Empty));

    private Task TestAsync() => RunAsync(async () => TestResult = await Api.TestDocumentStoreAsync(Store.Id, PageToken));

    private void Close() => Dialog.Close();

    private async Task ListAsync(string path)
    {
        Listing = await Api.BrowseDocumentStoreAsync(Store.Id, path, PageToken);
        Path = Listing.Path;
    }
}
