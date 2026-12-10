using Flowchemy.Core.Model;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Flowchemy.Web.Client.Editor;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// A project's page as the owner's design shows it (Q10, R1.24): a full-window editor with its own top bar (the way
/// back, the name with its rename pencil, the save state, Save and the project settings menu) above the workflow
/// editor (M4): the canvas with the round + for the widget panel, Check, the run button and the canvas controls. Save
/// (or Ctrl+S) sends the workflow with the version it was loaded at; a save from another tab or device in between is
/// reported with a way to reload (R1.14). Leaving with unsaved changes asks first.
/// </summary>
public sealed partial class ProjectPage : IDisposable
{
    private const int PickerPageSize = 100;
    private const int PickerPages = 10;

    // The settings menu, rendered with the project: its items are the only way to reach FilesAsync and DeleteAsync.
    private MudMenu? _settingsMenu;
    private WorkflowCanvas? _canvas;
    private int _version;
    private bool _saving;
    private bool _conflict;
    private bool _panelOpen;
    private bool _leaving;

    /// <summary>The project id, from the address.</summary>
    [Parameter]
    public Guid Id { get; set; }

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IEditorApi Editor { get; set; } = default!;

    [Inject]
    private UserPreferencesState Preferences { get; set; } = default!;

    private ProjectDto? Project { get; set; }

    private EditorSession? Session { get; set; }

    private WidgetPanelMode PanelMode => Preferences.Current.WidgetPanel;

    private bool CanSave => Session is { Model.IsDirty: true } && !_saving && !_conflict && !Busy;

    private string SaveState => Session switch
    {
        null => string.Empty,
        _ when _saving => "Saving…",
        _ when _conflict => "Not saved",
        { Model.IsDirty: true } => "Unsaved changes",
        _ => "All changes saved",
    };

    private string SaveStateClass => Session?.Model.IsDirty == true ? "save-state dirty" : "save-state mud-text-secondary";

    /// <summary>Stops listening to the editor and cancels pending calls.</summary>
    public new void Dispose()
    {
        if (Session is not null)
        {
            Session.Model.Changed -= OnEdited;
        }

        base.Dispose();
    }

    /// <inheritdoc />
    protected override async Task LoadAsync()
    {
        var project = Api.GetProjectAsync(Id, PageToken);
        var widgets = Editor.GetWidgetsAsync(PageToken);
        var workflow = Editor.GetWorkflowAsync(Id, WorkflowDocument.MainId, PageToken);
        Project = await project;
        var model = new EditorModel(await widgets);
        var loaded = await workflow;
        model.Load(loaded.Document);
        _version = loaded.Version;
        _conflict = false;
        if (Session is not null)
        {
            Session.Model.Changed -= OnEdited;
        }

        Session = new EditorSession(model, Id) { View = Preferences.Current.EditorView };
        model.Changed += OnEdited;
        _panelOpen = model.Nodes.Count == 0 || PanelMode == WidgetPanelMode.Docked;
        _ = LoadResourcesAsync(Session);
    }

    /// <inheritdoc />
    protected override string MessageFor(ApiException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Status switch
        {
            404 when Project is null => "This project doesn't exist, or it was deleted.",
            404 => "This project no longer exists. Go back to Projects.",
            _ => exception.Message,
        };
    }

    // The pickers' names: credentials, files, variables, API keys and stores. The editor works without them, so a
    // failure only leaves the pickers empty.
    private async Task LoadResourcesAsync(EditorSession session)
    {
        try
        {
            var credentials = Api.GetCredentialsAsync(PageToken);
            var files = Api.GetFilesAsync(Id, PageToken);
            var variables = AllNamesAsync(async page => (await Api.GetVariablesAsync(null, page, PickerPageSize, PageToken)).Items.Select(item => item.Name), PageToken);
            var keys = AllNamesAsync(async page => (await Api.GetApiKeysAsync(null, page, PickerPageSize, PageToken)).Items.Select(item => item.Name), PageToken);
            var stores = AllNamesAsync(async page => (await Api.GetDocumentStoresAsync(null, page, PickerPageSize, PageToken)).Items.Select(item => item.Name), PageToken);
            session.SetResources(
                [.. (await credentials).Select(credential => credential.Name)],
                await files,
                WorkspaceNames.Of(await variables, await keys, await stores));
            await InvokeAsync(StateHasChanged);
        }
        catch (ApiException)
        {
            // The pickers stay empty; the editor still works.
        }
        catch (OperationCanceledException)
        {
            // The page went away.
        }
    }

    private static async Task<List<string>> AllNamesAsync(Func<int, Task<IEnumerable<string>>> page, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        for (var number = 1; number <= PickerPages && !cancellationToken.IsCancellationRequested; number++)
        {
            var items = (await page(number)).ToList();
            names.AddRange(items);
            if (items.Count < PickerPageSize)
            {
                break;
            }
        }

        return names;
    }

    private void OnEdited() => _ = InvokeAsync(StateHasChanged);

    private void NotYet(string feature, string milestone) =>
        Snackbar.Add($"{feature} arrives in milestone {milestone} of this iteration.", Severity.Info);

    private void Hint(string message) => Snackbar.Add(message, Severity.Warning);

    private async Task SaveAsync()
    {
        if (!CanSave || Session is not { } session)
        {
            return;
        }

        var changes = session.Model.Changes;
        var document = session.Model.ToDocument();
        _saving = true;
        try
        {
            await RunAsync(async () =>
            {
                try
                {
                    var saved = await Editor.SaveWorkflowAsync(Id, new WorkflowSaveDto(_version, document), PageToken);
                    _version = saved.Version;
                    session.Model.MarkSaved(changes);
                }
                catch (ApiException exception) when (exception.Status == 409)
                {
                    _conflict = true;
                }
            });
        }
        finally
        {
            _saving = false;
        }
    }

    private async Task ReloadAsync()
    {
        _conflict = false;
        await RunAsync(LoadAsync);
    }

    private async Task ConfirmLeaveAsync(LocationChangingContext context)
    {
        if (_leaving || Session?.Model.IsDirty != true)
        {
            return;
        }

        var leave = await Dialogs.ShowMessageBoxAsync(
            "Leave without saving?",
            "This workflow has changes that aren't saved. If you leave now, they are lost.",
            yesText: "Leave",
            cancelText: "Stay");
        if (leave != true)
        {
            context.PreventNavigation();
        }
    }

    private void TogglePanel() => _panelOpen = !_panelOpen;

    private void ClosePanel() => _panelOpen = false;

    private async Task AddAsync(string typeId)
    {
        await _canvas!.AddAtCentreAsync(typeId);
        if (PanelMode == WidgetPanelMode.Floating)
        {
            _panelOpen = false;
        }
    }

    private Task ToggleLockAsync() => _canvas!.SetLockedAsync(!_canvas.Locked);

    private Task SetPanelModeAsync(WidgetPanelMode mode) => SavePreferenceAsync(new PreferencesChangeDto(WidgetPanel: mode));

    private Task SaveViewAsync(EditorView view) => SavePreferenceAsync(new PreferencesChangeDto(EditorView: view));

    private async Task SavePreferenceAsync(PreferencesChangeDto change)
    {
        try
        {
            await Preferences.SaveAsync(change, PageToken);
        }
        catch (ApiException exception) when (exception.Status == ApiException.Unauthorized)
        {
            Navigation.NavigateToSignIn();
        }
        catch (ApiException)
        {
            // The choice applies on this page anyway; it just isn't remembered.
            Snackbar.Add("Your choice applies here, but it couldn't be remembered.", Severity.Info);
        }
    }

    private async Task RenameAsync()
    {
        var current = Project!;
        if (await ProjectDialog.ShowAsync(Dialogs, "Edit project", "Save", new ProjectInputDto(current.Name, current.Description, current.Category)) is not { } input)
        {
            return;
        }

        await RunAsync(async () => Project = await Api.UpdateProjectAsync(Id, input, PageToken));
    }

    // MudBlazor closes a menu only once its item's handler has finished, which for a dialog is when the dialog closes,
    // so items that open one close the menu first rather than leave it open behind the dialog.
    private Task CloseSettingsMenuAsync() => _settingsMenu!.CloseMenuAsync();

    private async Task FilesAsync()
    {
        await CloseSettingsMenuAsync();
        await ProjectFilesDialog.ShowAsync(Dialogs, Id, Project!.Name);
        if (Session is { } session)
        {
            // Files added or removed there are what the file fields offer.
            _ = LoadResourcesAsync(session);
        }
    }

    private async Task DeleteAsync()
    {
        await CloseSettingsMenuAsync();
        if (!await ProjectDialog.ConfirmDeleteAsync(Dialogs, Project!.Name))
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Api.DeleteProjectAsync(Id, PageToken);

            // The deleted project's address leaves the history, so Back doesn't lead to a page that no longer exists.
            _leaving = true;
            Navigation.NavigateTo("projects", replace: true);
        });
    }
}
