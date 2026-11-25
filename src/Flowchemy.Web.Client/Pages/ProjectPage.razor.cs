using System.Globalization;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;

namespace Flowchemy.Web.Client.Pages;

/// <summary>
/// A project (R1.15): a top bar with the way back to Projects and the name with its rename pencil (Q10), and the
/// project's files, which can be uploaded and deleted. The file types and the size limit come from the server
/// (<see cref="IFlowchemyApi.GetLimitsAsync"/>). The workflow editor joins it in M4.
/// </summary>
public sealed partial class ProjectPage
{
    /// <summary>The project id, from the address.</summary>
    [Parameter]
    public Guid Id { get; set; }

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    private ProjectDto? Project { get; set; }

    private IReadOnlyList<StoredFileDto> Files { get; set; } = [];

    private LimitsDto? Limits { get; set; }

    private string Accept => string.Join(",", Limits?.UploadExtensions ?? []);

    private string UploadRules =>
        $"Files of type {string.Join(", ", Limits?.UploadExtensions ?? [])}, up to {SizeText(Limits?.UploadBytes ?? 0)}.";

    /// <inheritdoc />
    protected override async Task LoadAsync()
    {
        Project = await Api.GetProjectAsync(Id, PageToken);
        Files = await Api.GetFilesAsync(Id, PageToken);
        Limits ??= await Api.GetLimitsAsync(PageToken);
    }

    /// <inheritdoc />
    protected override string MessageFor(ApiException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Status switch
        {
            404 when Project is null => "This project doesn't exist, or it was deleted.",
            404 => "This project or file no longer exists. Reload the page.",
            _ => exception.Message,
        };
    }

    private static string SizeText(long bytes) => bytes switch
    {
        < 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes} B"),
        < 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024):0.#} MB"),
    };

    private async Task UploadAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;
        var maxBytes = Limits!.UploadBytes;
        if (file.Size > maxBytes)
        {
            Error = $"The file is larger than {SizeText(maxBytes)}.";
            return;
        }

        await RunAsync(async () =>
        {
            await using var content = file.OpenReadStream(maxBytes, PageToken);
            await Api.UploadFileAsync(Id, file.Name, content, PageToken);
            Files = await Api.GetFilesAsync(Id, PageToken);
        });
    }

    private Task DeleteFileAsync(Guid fileId) => RunAsync(async () =>
    {
        await Api.DeleteFileAsync(Id, fileId, PageToken);
        Files = await Api.GetFilesAsync(Id, PageToken);
    });

    private async Task RenameAsync()
    {
        var current = Project!;
        if (await ProjectDialog.ShowAsync(Dialogs, "Edit project", "Save", new ProjectInputDto(current.Name, current.Description)) is not { } input)
        {
            return;
        }

        await RunAsync(async () => Project = await Api.UpdateProjectAsync(Id, input, PageToken));
    }
}
