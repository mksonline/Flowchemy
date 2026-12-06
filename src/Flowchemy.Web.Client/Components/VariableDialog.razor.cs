using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Pages;
using Flowchemy.Web.Client.Variables;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Components;

/// <summary>
/// Creates or edits a variable (R1.38, owner decision Q18): its name, whether it is static or runtime, and a static
/// variable's value with the type inferred from it. It saves through the API itself, so a problem such as a name in use
/// shows on its field and the dialog stays open. Open it with <see cref="ShowAsync"/>; <see cref="ConfirmDeleteAsync"/>
/// asks before a variable is deleted.
/// </summary>
public sealed partial class VariableDialog : ApiPageBase
{
    /// <summary>The longest static value, as the server allows.</summary>
    public const int MaxValueLength = 4000;

    /// <summary>The variable to edit, or <see langword="null"/> to create one.</summary>
    [Parameter]
    public VariableDto? Existing { get; set; }

    /// <summary>The text of the button that saves, such as "Create" or "Save".</summary>
    [Parameter]
    public string SaveText { get; set; } = "Save";

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    private string Name { get; set; } = string.Empty;

    private VariableKind Kind { get; set; }

    private string Value { get; set; } = string.Empty;

    private bool Renamed => Existing is not null && !string.Equals(Existing.Name, Name.Trim(), StringComparison.Ordinal) && VariableNames.IsValid(Name.Trim());

    private string NameHelp => $"Used in widget text as {VariableText.Prefix}{(VariableNames.IsValid(Name.Trim()) ? Name.Trim() : "Name")}. {VariableNames.Rule}";

    // The rule shows once something is typed; the server's problem (such as a name in use) until the next save.
    private string? NameError => Name.Length > 0 && !VariableNames.IsValid(Name.Trim()) ? VariableNames.Rule : ProblemText("name");

    private string TypeHelp => $"Type: {VariableTypes.Label(VariableTypes.Infer(Value))}, inferred from the value.";

    private string? ValueError => VariableText.HasReferences(Value)
        ? $"{VariableText.Prefix} always starts a variable reference, and a value can't refer to another variable."
        : ProblemText("value");

    private bool CanSave => !Busy && VariableNames.IsValid(Name.Trim()) && (Kind == VariableKind.Runtime || !VariableText.HasReferences(Value));

    /// <summary>Opens the dialog and waits for the user.</summary>
    /// <param name="dialogs">The dialog service.</param>
    /// <param name="title">The dialog title, such as "New variable".</param>
    /// <param name="saveText">The text of the button that saves.</param>
    /// <param name="existing">The variable to edit, or <see langword="null"/> to create one.</param>
    /// <returns>The saved variable, or <see langword="null"/> when the user cancelled.</returns>
    public static async Task<VariableDto?> ShowAsync(IDialogService dialogs, string title, string saveText, VariableDto? existing = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var parameters = new DialogParameters<VariableDialog>
        {
            { dialog => dialog.Existing, existing },
            { dialog => dialog.SaveText, saveText },
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var reference = await dialogs.ShowAsync<VariableDialog>(title, parameters, options);
        var result = await reference.Result;
        return result is { Canceled: false, Data: VariableDto saved } ? saved : null;
    }

    /// <summary>Asks whether to delete a variable, naming the projects that still use it.</summary>
    /// <param name="dialogs">The dialog service.</param>
    /// <param name="name">The variable's name.</param>
    /// <param name="projects">The projects whose saved workflows refer to it.</param>
    /// <returns><see langword="true"/> when the user chose Delete.</returns>
    public static async Task<bool> ConfirmDeleteAsync(IDialogService dialogs, string name, IReadOnlyList<string> projects)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(projects);
        var use = projects.Count == 0
            ? "No saved project uses it."
            : $"These projects still use {VariableText.Prefix}{name}, which will stop working: {string.Join(", ", projects)}.";
        var answer = await dialogs.ShowMessageBoxAsync(new MessageBoxOptions
        {
            Title = "Delete variable",
            Message = $"Delete \"{name}\"? {use} This can't be undone.",
            YesText = "Delete",
            CancelText = "Keep",
        });
        return answer == true;
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        Name = Existing?.Name ?? string.Empty;
        Kind = Existing?.Kind ?? VariableKind.Static;
        Value = Existing?.Value ?? string.Empty;
    }

    /// <inheritdoc />
    protected override Task LoadAsync() => Task.CompletedTask;

    private void Cancel() => Dialog.Cancel();

    private Task SaveAsync() => RunFormAsync(
        async () =>
        {
            var input = new VariableInputDto(Name.Trim(), Kind, Kind == VariableKind.Static ? Value : null);
            var saved = Existing is null
                ? await Api.CreateVariableAsync(input, PageToken)
                : await Api.UpdateVariableAsync(Existing.Id, input, PageToken);
            Dialog.Close(DialogResult.Ok(saved));
        },
        "name",
        "value");
}
