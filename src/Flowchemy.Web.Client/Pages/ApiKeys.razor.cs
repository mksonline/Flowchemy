using Flowchemy.Core.References;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// The workspace's API keys (R1.39, owner decision Q19), laid out like the Projects page: tiles or a list, six to a
/// page, search over name and description (Ctrl+F), Add New, edit (the description, or a new value) and delete. A key's
/// value never reaches the browser after it is typed: the page only says when it was set. Each tile shows the reference
/// to write in a widget property that sends the key to a server, <c>$api:Name</c>. The tiles or list choice is the same
/// preference as the Projects page's (DEC-028).
/// </summary>
public sealed partial class ApiKeys
{
    /// <summary>Keys per page, as on the Projects page.</summary>
    public const int PageSize = Projects.PageSize;

    private const string Subtitle = "Secrets kept encrypted on the server and used by name as $api:Name in the widget fields that send them to a server. A value is never shown again.";

    // A fixed mask: its length says nothing about the value's.
    private const string Mask = "••••••••••••";

    private int _listVersion;

    [Inject]
    private UserPreferencesState Preferences { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    private ApiKeyPageDto? Result { get; set; }

    private string SearchText { get; set; } = string.Empty;

    private int CurrentPage { get; set; } = 1;

    private ProjectView View { get; set; }

    /// <summary>The reference to write in a widget property, such as <c>$api:OpenAIKey</c>.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The reference.</returns>
    public static string Reference(ApiKeyDto key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ReferenceSyntax.ApiKey.Reference(key.Name);
    }

    /// <inheritdoc />
    protected override void OnInitialized() => View = Preferences.Current.ProjectView;

    /// <inheritdoc />
    protected override Task LoadAsync() => ReloadAsync();

    private static string DescriptionText(ApiKeyDto key) => key.Description ?? "No description";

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
        if (await ApiKeyDialog.ShowAsync(Dialogs, "New API key", "Create") is not null)
        {
            await RunAsync(ReloadAsync);
        }
    }

    private async Task EditAsync(ApiKeyDto key)
    {
        if (await ApiKeyDialog.ShowAsync(Dialogs, "Edit API key", "Save", key) is not null)
        {
            await RunAsync(ReloadAsync);
        }
    }

    // The confirmation names the projects whose saved workflows still refer to the key (section K).
    private async Task DeleteAsync(ApiKeyDto key)
    {
        UsageDto? usage = null;
        await RunAsync(async () => usage = await Api.GetApiKeyUsageAsync(key.Id, PageToken));
        if (usage is null || !await ReferenceDelete.ConfirmAsync(Dialogs, ReferenceSyntax.ApiKey, key.Name, usage.Projects))
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Api.DeleteApiKeyAsync(key.Id, PageToken);
            await ReloadAsync();
        });
    }

    // Searches overlap while the user types; only the answer to the newest request is shown. The server serves the
    // last page when the one asked for is gone (after a delete), so the page number follows its answer.
    private async Task ReloadAsync()
    {
        var version = ++_listVersion;
        var result = await Api.GetApiKeysAsync(SearchText, CurrentPage, PageSize, PageToken);
        if (version == _listVersion)
        {
            Result = result;
            CurrentPage = result.Page;
        }
    }
}
