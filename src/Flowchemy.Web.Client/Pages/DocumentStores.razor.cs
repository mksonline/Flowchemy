using Flowchemy.Core.References;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// The workspace's document stores (R1.40, owner decision Q20), laid out like the Projects page: tiles or a list, six to
/// a page, search over name, description and location (Ctrl+F), Add New, edit, Browse (with Test) and delete. A store
/// shows its kind, what widgets may do with it, where it is (a root's name and a folder, never the server's path) and
/// the reference to write in a widget's store field, <c>$store:Name</c>. A OneDrive store that isn't connected offers
/// Connect, which goes to Microsoft's sign-in and comes back here with <c>?onedrive=</c> and the outcome.
/// </summary>
public sealed partial class DocumentStores
{
    /// <summary>Stores per page, as on the Projects page.</summary>
    public const int PageSize = Projects.PageSize;

    private const string Subtitle = "Folders on this server, on network shares or in OneDrive that widgets read from, or add to, as $store:Name.";

    private int _listVersion;

    [Inject]
    private UserPreferencesState Preferences { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    /// <summary>How the OneDrive sign-in ended, from its callback: connected, cancelled, expired or failed.</summary>
    [SupplyParameterFromQuery(Name = "onedrive")]
    public string? OneDriveOutcome { get; set; }

    private DocumentStorePageDto? Result { get; set; }

    private string SearchText { get; set; } = string.Empty;

    private int CurrentPage { get; set; } = 1;

    private ProjectView View { get; set; }

    /// <summary>The tile colour of a store's kind: blue for local, green for network, purple for OneDrive.</summary>
    /// <param name="store">The store.</param>
    /// <returns>The accent number.</returns>
    public static int AccentOf(DocumentStoreDto store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return store.Kind switch
        {
            DocumentStoreKind.Local => 3,
            DocumentStoreKind.Network => 5,
            _ => 0,
        };
    }

    /// <summary>The reference to write in a widget's store field, such as <c>$store:Docs</c>.</summary>
    /// <param name="store">The store.</param>
    /// <returns>The reference.</returns>
    public static string Reference(DocumentStoreDto store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return ReferenceSyntax.Store.Reference(store.Name);
    }

    /// <summary>Where a store is, in the words of the page: its root (or OneDrive and the account) and its folder.</summary>
    /// <param name="store">The store.</param>
    /// <returns>Such as <c>Documents › Contracts/2026</c> or <c>OneDrive (Ada) › Contracts</c>.</returns>
    public static string Location(DocumentStoreDto store) => Location(store, string.Empty);

    /// <summary>Where a folder of a store is, such as <c>Documents › Contracts/2026</c> for the folder 2026 of a store on Contracts.</summary>
    /// <param name="store">The store.</param>
    /// <param name="path">A folder inside the store; empty for the store's own folder.</param>
    /// <returns>The root (or OneDrive and the account) and the folder inside it.</returns>
    public static string Location(DocumentStoreDto store, string path)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(path);
        var place = store.Kind == DocumentStoreKind.OneDrive
            ? store.Account is { Length: > 0 } account ? $"OneDrive ({account})" : "OneDrive"
            : store.Root ?? "?";
        var folder = string.Join('/', new[] { store.Folder, path }.Where(part => part.Length > 0));
        return folder.Length == 0 ? $"{place} › whole {(store.Kind == DocumentStoreKind.OneDrive ? "drive" : "root")}" : $"{place} › {folder}";
    }

    /// <summary>The words for a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>Such as "Local folder".</returns>
    public static string KindLabel(DocumentStoreKind kind) => kind switch
    {
        DocumentStoreKind.Local => "Local folder",
        DocumentStoreKind.Network => "Network share",
        _ => "OneDrive",
    };

    /// <summary>The icon of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The MudBlazor icon.</returns>
    public static string KindIcon(DocumentStoreKind kind) => kind switch
    {
        DocumentStoreKind.Local => Icons.Material.Filled.Folder,
        DocumentStoreKind.Network => Icons.Material.Filled.Lan,
        _ => Icons.Material.Filled.Cloud,
    };

    /// <inheritdoc />
    protected override void OnInitialized() => View = Preferences.Current.ProjectView;

    /// <inheritdoc />
    protected override Task LoadAsync()
    {
        switch (OneDriveOutcome)
        {
            case "connected":
                Snackbar.Add("OneDrive is connected.", Severity.Success);
                break;
            case "cancelled":
                Snackbar.Add("The OneDrive sign-in was cancelled.", Severity.Info);
                break;
            case "expired":
                Snackbar.Add("That OneDrive sign-in had expired or was already used. Press Connect again.", Severity.Warning);
                break;
            case "failed":
                Snackbar.Add("OneDrive couldn't be connected. Check the app's setup, then press Connect again.", Severity.Error);
                break;
        }

        return ReloadAsync();
    }

    private static string AccessLabel(DocumentStoreDto store) => store.CanAdd ? "Read and add" : "Read only";

    private static string DescriptionText(DocumentStoreDto store) => store.Description ?? "No description";

    private void Connect(DocumentStoreDto store) => Navigation.NavigateTo($"api/v1/document-stores/{store.Id}/connect", forceLoad: true);

    private Task SearchAsync(string text)
    {
        SearchText = text;
        CurrentPage = 1;
        return RunAsync(ReloadAsync);
    }

    private Task GoToPageAsync(int page)
    {
        CurrentPage = page;
        return RunAsync(ReloadAsync);
    }

    private Task ChangeViewAsync(ProjectView view) => RunAsync(() =>
    {
        View = view;
        return Preferences.SaveAsync(new PreferencesChangeDto(ProjectView: view), PageToken);
    });

    private async Task AddAsync()
    {
        if (await DocumentStoreDialog.ShowAsync(Dialogs, "New document store", "Create") is { } created)
        {
            await RunAsync(ReloadAsync);
            if (created.Connected == false)
            {
                Snackbar.Add($"Press Connect on {created.Name} to sign in to OneDrive.", Severity.Info);
            }
        }
    }

    private async Task EditAsync(DocumentStoreDto store)
    {
        if (await DocumentStoreDialog.ShowAsync(Dialogs, "Edit document store", "Save", store) is not null)
        {
            await RunAsync(ReloadAsync);
        }
    }

    private Task BrowseAsync(DocumentStoreDto store) => StoreBrowseDialog.ShowAsync(Dialogs, store);

    // The confirmation names the projects whose saved workflows still refer to the store (section K).
    private async Task DeleteAsync(DocumentStoreDto store)
    {
        UsageDto? usage = null;
        await RunAsync(async () => usage = await Api.GetDocumentStoreUsageAsync(store.Id, PageToken));
        if (usage is null || !await ReferenceDelete.ConfirmAsync(Dialogs, ReferenceSyntax.Store, store.Name, usage.Projects))
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Api.DeleteDocumentStoreAsync(store.Id, PageToken);
            await ReloadAsync();
        });
    }

    // Searches overlap while the user types; only the answer to the newest request is shown. The server serves the
    // last page when the one asked for is gone (after a delete), so the page number follows its answer.
    private async Task ReloadAsync()
    {
        var version = ++_listVersion;
        var result = await Api.GetDocumentStoresAsync(SearchText, CurrentPage, PageSize, PageToken);
        if (version == _listVersion)
        {
            Result = result;
            CurrentPage = result.Page;
        }
    }
}
