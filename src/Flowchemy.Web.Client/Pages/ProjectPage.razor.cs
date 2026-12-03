using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// A project's page as the owner's design shows it (Q10, R1.24): a full-window editor with its own top bar (the way
/// back, the name with its rename pencil, the save state, Save and the project settings menu) above a dotted canvas
/// with the round "+", Check and run buttons and the canvas controls. The workflow editor fills the canvas in M4; until
/// then the controls say when they arrive. The settings menu opens the project's files and deletes the project.
/// </summary>
public sealed partial class ProjectPage
{
    /// <summary>The project id, from the address.</summary>
    [Parameter]
    public Guid Id { get; set; }

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    // The settings menu, rendered with the project: its items are the only way to reach FilesAsync and DeleteAsync.
    private MudMenu? _settingsMenu;

    private ProjectDto? Project { get; set; }

    /// <inheritdoc />
    protected override async Task LoadAsync() => Project = await Api.GetProjectAsync(Id, PageToken);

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

    private void NotYet(string feature, string milestone) =>
        Snackbar.Add($"{feature} arrives in milestone {milestone} of this iteration.", Severity.Info);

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
            Navigation.NavigateTo("projects", replace: true);
        });
    }
}
