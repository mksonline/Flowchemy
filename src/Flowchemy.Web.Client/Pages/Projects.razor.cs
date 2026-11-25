using System.Globalization;
using Flowchemy.Web.Client.Api;

namespace Flowchemy.Web.Client.Pages;

/// <summary>The project list (R1.13): search, create, rename and describe, and delete with a confirmation.</summary>
public sealed partial class Projects
{
    private int _listVersion;

    private IReadOnlyList<ProjectDto>? Items { get; set; }

    private string SearchText { get; set; } = string.Empty;

    private string NewName { get; set; } = string.Empty;

    private string? NewDescription { get; set; }

    private Guid? EditingId { get; set; }

    private string EditName { get; set; } = string.Empty;

    private string? EditDescription { get; set; }

    private Guid? ConfirmingDeleteId { get; set; }

    /// <inheritdoc />
    protected override Task LoadAsync() => ReloadAsync();

    private static string Updated(ProjectDto project) =>
        project.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private Task SearchAsync(string text)
    {
        SearchText = text;
        return RunAsync(ReloadAsync);
    }

    private Task CreateAsync() => RunAsync(async () =>
    {
        await Api.CreateProjectAsync(new ProjectInputDto(NewName, NewDescription), PageToken);
        NewName = string.Empty;
        NewDescription = null;
        await ReloadAsync();
    });

    private void StartEdit(ProjectDto project)
    {
        ConfirmingDeleteId = null;
        EditingId = project.Id;
        EditName = project.Name;
        EditDescription = project.Description;
    }

    private void CancelEdit() => EditingId = null;

    private Task SaveEditAsync() => RunAsync(async () =>
    {
        await Api.UpdateProjectAsync(EditingId!.Value, new ProjectInputDto(EditName, EditDescription), PageToken);
        EditingId = null;
        await ReloadAsync();
    });

    private Task DeleteAsync(Guid id) => RunAsync(async () =>
    {
        await Api.DeleteProjectAsync(id, PageToken);
        ConfirmingDeleteId = null;
        await ReloadAsync();
    });

    // Searches overlap while the user types; only the answer to the newest request is shown.
    private async Task ReloadAsync()
    {
        var version = ++_listVersion;
        var items = await Api.GetProjectsAsync(SearchText, PageToken);
        if (version == _listVersion)
        {
            Items = items;
        }
    }
}
