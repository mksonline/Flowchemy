using System.Globalization;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// The landing page (R1.13, Q10): projects as coloured tiles or a list, a page at a time, with search, Add New, rename
/// and delete. The view and the page size are the user's preferences (DEC-028).
/// </summary>
public sealed partial class Projects
{
    /// <summary>How many tile colours there are (<c>accent-0</c> to <c>accent-7</c> in the page's styles).</summary>
    public const int AccentCount = 8;

    private int _listVersion;

    [Inject]
    private UserPreferencesState Preferences { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    private ProjectPageDto? Result { get; set; }

    private string SearchText { get; set; } = string.Empty;

    private int CurrentPage { get; set; } = 1;

    private ProjectView View { get; set; }

    private int PageSize { get; set; }

    private int PageCount => Result is null ? 1 : Math.Max(1, (Result.Total + Result.PageSize - 1) / Result.PageSize);

    private string Range
    {
        get
        {
            var first = ((Result!.Page - 1) * Result.PageSize) + 1;
            return string.Create(CultureInfo.CurrentCulture, $"Items {first} to {first + Result.Items.Count - 1} of {Result.Total}");
        }
    }

    /// <summary>The tile colour of a project: stable, and spread over <see cref="AccentCount"/> colours.</summary>
    /// <param name="project">The project.</param>
    /// <returns>A number from 0 to <see cref="AccentCount"/> − 1.</returns>
    public static int AccentOf(ProjectDto project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return (int)((uint)project.Id.GetHashCode() % AccentCount);
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        View = Preferences.Current.ProjectView;
        PageSize = Preferences.Current.ProjectPageSize;
    }

    /// <inheritdoc />
    protected override Task LoadAsync() => ReloadAsync();

    private static string Updated(ProjectDto project) =>
        project.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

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

    // The list changes at once; saving the choice comes after, so a failed save leaves a consistent page.
    private Task ChangePageSizeAsync(int size) => RunAsync(async () =>
    {
        PageSize = size;
        CurrentPage = 1;
        await ReloadAsync();
        await Preferences.SaveAsync(new PreferencesChangeDto(ProjectPageSize: size), PageToken);
    });

    private Task ChangeViewAsync(ProjectView view) => RunAsync(() =>
    {
        View = view;
        return Preferences.SaveAsync(new PreferencesChangeDto(ProjectView: view), PageToken);
    });

    private async Task AddAsync()
    {
        if (await ProjectDialog.ShowAsync(Dialogs, "New project", "Create") is not { } input)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var project = await Api.CreateProjectAsync(input, PageToken);
            Navigation.NavigateTo($"projects/{project.Id}");
        });
    }

    private async Task RenameAsync(ProjectDto project)
    {
        if (await ProjectDialog.ShowAsync(Dialogs, "Edit project", "Save", new ProjectInputDto(project.Name, project.Description)) is not { } input)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Api.UpdateProjectAsync(project.Id, input, PageToken);
            await ReloadAsync();
        });
    }

    private async Task DeleteAsync(ProjectDto project)
    {
        var confirmed = await Dialogs.ShowMessageBoxAsync(new MessageBoxOptions
        {
            Title = "Delete project",
            Message = $"Delete \"{project.Name}\" with its workflows and files? This can't be undone.",
            YesText = "Delete",
            CancelText = "Keep",
        });
        if (confirmed != true)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Api.DeleteProjectAsync(project.Id, PageToken);
            await ReloadAsync();
        });
    }

    // Searches overlap while the user types; only the answer to the newest request is shown. The server serves the
    // last page when the one asked for is gone (after a delete), so the page number follows its answer.
    private async Task ReloadAsync()
    {
        var version = ++_listVersion;
        var result = await Api.GetProjectsAsync(SearchText, CurrentPage, PageSize, PageToken);
        if (version == _listVersion)
        {
            Result = result;
            CurrentPage = result.Page;
        }
    }
}
