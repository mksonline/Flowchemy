using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Components;

/// <summary>
/// Asks for a project's name and description: for Add New on the Projects page, and for renaming a project there or
/// on its own page. Open it with <see cref="ShowAsync"/>.
/// </summary>
public sealed partial class ProjectDialog
{
    /// <summary>The name the field starts with.</summary>
    [Parameter]
    public string InitialName { get; set; } = string.Empty;

    /// <summary>The description the field starts with.</summary>
    [Parameter]
    public string? InitialDescription { get; set; }

    /// <summary>The text of the button that accepts, such as "Create" or "Save".</summary>
    [Parameter]
    public string SaveText { get; set; } = "Save";

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    private string Name { get; set; } = string.Empty;

    private string? Description { get; set; }

    /// <summary>Opens the dialog and waits for the user.</summary>
    /// <param name="dialogs">The dialog service.</param>
    /// <param name="title">The dialog title, such as "New project".</param>
    /// <param name="saveText">The text of the button that accepts.</param>
    /// <param name="current">The project's current name and description, when renaming.</param>
    /// <returns>The trimmed name and description, or <see langword="null"/> when the user cancelled.</returns>
    public static async Task<ProjectInputDto?> ShowAsync(IDialogService dialogs, string title, string saveText, ProjectInputDto? current = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var parameters = new DialogParameters<ProjectDialog>
        {
            { dialog => dialog.InitialName, current?.Name ?? string.Empty },
            { dialog => dialog.InitialDescription, current?.Description },
            { dialog => dialog.SaveText, saveText },
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var reference = await dialogs.ShowAsync<ProjectDialog>(title, parameters, options);
        var result = await reference.Result;
        return result is { Canceled: false, Data: ProjectInputDto input } ? input : null;
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        Name = InitialName;
        Description = InitialDescription;
    }

    private void Cancel() => Dialog.Cancel();

    private void Submit() =>
        Dialog.Close(DialogResult.Ok(new ProjectInputDto(Name.Trim(), string.IsNullOrWhiteSpace(Description) ? null : Description.Trim())));
}
