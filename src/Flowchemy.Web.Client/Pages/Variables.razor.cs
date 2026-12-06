using Flowchemy.Core.References;
using Flowchemy.Core.Variables;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// The workspace's variables (R1.38, owner decision Q18), laid out like the Projects page: tiles or a list, six to a
/// page, search over name and value (Ctrl+F), Add New, edit and delete. A static variable shows its value and the type
/// inferred from it; a runtime variable has no value until a run sets it. Each tile shows the reference to write in a
/// widget's text, <c>$var:Name</c>. The tiles or list choice is the same preference as the Projects page's (DEC-028).
/// </summary>
public sealed partial class Variables
{
    /// <summary>Variables per page, as on the Projects page.</summary>
    public const int PageSize = Projects.PageSize;

    private const string Subtitle = "Values used in any widget's text as $var:Name: static ones you type here, runtime ones a run sets.";

    private int _listVersion;

    [Inject]
    private UserPreferencesState Preferences { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    private VariablePageDto? Result { get; set; }

    private string SearchText { get; set; } = string.Empty;

    private int CurrentPage { get; set; } = 1;

    private ProjectView View { get; set; }

    /// <summary>The tile colour of a variable: teal (<c>accent-1</c>) for static, orange (<c>accent-2</c>) for runtime.</summary>
    /// <param name="variable">The variable.</param>
    /// <returns>The accent number.</returns>
    public static int AccentOf(VariableDto variable)
    {
        ArgumentNullException.ThrowIfNull(variable);
        return variable.Kind == VariableKind.Runtime ? 2 : 1;
    }

    /// <summary>The reference to write in a widget's text, such as <c>$var:Audience</c>.</summary>
    /// <param name="variable">The variable.</param>
    /// <returns>The reference.</returns>
    public static string Reference(VariableDto variable)
    {
        ArgumentNullException.ThrowIfNull(variable);
        return ReferenceSyntax.Variable.Reference(variable.Name);
    }

    /// <inheritdoc />
    protected override void OnInitialized() => View = Preferences.Current.ProjectView;

    /// <inheritdoc />
    protected override Task LoadAsync() => ReloadAsync();

    private static string KindLabel(VariableDto variable) => variable.Kind == VariableKind.Runtime ? "Runtime" : "Static";

    private static string TypeLabel(VariableDto variable) => variable.Type is { } type ? VariableTypes.Label(type) : "Set by a run";

    private static string ValueText(VariableDto variable) => variable.Value switch
    {
        null => "No value until a run sets it",
        "" => "(empty)",
        var value => value,
    };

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
        if (await VariableDialog.ShowAsync(Dialogs, "New variable", "Create") is not null)
        {
            await RunAsync(ReloadAsync);
        }
    }

    private async Task EditAsync(VariableDto variable)
    {
        if (await VariableDialog.ShowAsync(Dialogs, "Edit variable", "Save", variable) is not null)
        {
            await RunAsync(ReloadAsync);
        }
    }

    // The confirmation names the projects whose saved workflows still refer to the variable (section K).
    private async Task DeleteAsync(VariableDto variable)
    {
        UsageDto? usage = null;
        await RunAsync(async () => usage = await Api.GetVariableUsageAsync(variable.Id, PageToken));
        if (usage is null || !await ReferenceDelete.ConfirmAsync(Dialogs, ReferenceSyntax.Variable, variable.Name, usage.Projects))
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Api.DeleteVariableAsync(variable.Id, PageToken);
            await ReloadAsync();
        });
    }

    // Searches overlap while the user types; only the answer to the newest request is shown. The server serves the
    // last page when the one asked for is gone (after a delete), so the page number follows its answer.
    private async Task ReloadAsync()
    {
        var version = ++_listVersion;
        var result = await Api.GetVariablesAsync(SearchText, CurrentPage, PageSize, PageToken);
        if (version == _listVersion)
        {
            Result = result;
            CurrentPage = result.Page;
        }
    }
}
