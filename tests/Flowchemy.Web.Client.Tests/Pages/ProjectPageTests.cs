using Bunit;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Pages;
using Flowchemy.Web.Client.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Flowchemy.Web.Client.Tests.Pages;

/// <summary>A project's page (R1.15, Q10): the top bar with back and rename, upload rules from the server, upload and delete of files.</summary>
public sealed class ProjectPageTests : ClientTestContext
{
    private readonly ProjectDto _project;

    public ProjectPageTests() => _project = Api.AddProject("Hello World", "First try");

    [Fact]
    public void Render_Prerendering_ShowsLoadingAndCallsNothing()
    {
        SetRendererInfo(new RendererInfo("Static", isInteractive: false));

        var cut = RenderPage();

        Assert.NotNull(cut.Find("#loading"));
        Assert.Empty(Api.Calls);
    }

    [Fact]
    public void Render_Project_ShowsDetailsAndTheServersUploadRules()
    {
        var cut = RenderPage();

        Assert.Equal("Hello World", cut.Find("h1#name").TextContent);
        Assert.Equal("First try", cut.Find("#description").TextContent);
        Assert.Equal("Files of type .md, .txt, up to 20 MB.", cut.Find("#rules").TextContent);
        Assert.Equal(".md,.txt", cut.Find("#upload").GetAttribute("accept"));
        Assert.Equal("No files yet.", cut.Find("#no-files").TextContent);
    }

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(3 * 1024 * 1024, "3 MB")]
    public void Render_Files_ListsThemWithTheirSize(long length, string size)
    {
        Api.AddFile(_project.Id, "notes.md", length);

        var cut = RenderPage();

        Assert.Contains($"notes.md ({size})", cut.Find(".mud-list").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_MissingProject_SaysItDoesntExist()
    {
        var cut = Render<ProjectPage>(parameters => parameters.Add(page => page.Id, Api.NextId()));

        Assert.Equal("This project doesn't exist, or it was deleted.", cut.Find("#error").TextContent.Trim());
        Assert.Empty(cut.FindAll("#loading"));
    }

    [Fact]
    public void Upload_SmallFile_SendsItAndListsIt()
    {
        var cut = RenderPage();

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("# Hello", "notes.md"));

        cut.WaitForAssertion(() => Assert.Contains("notes.md", cut.Find(".mud-list").TextContent, StringComparison.Ordinal));
        var upload = Assert.Single(Api.Uploads);
        Assert.Equal((_project.Id, "notes.md"), (upload.ProjectId, upload.FileName));
        Assert.Equal("# Hello"u8.ToArray(), upload.Content);
    }

    [Fact]
    public void Upload_FileOverTheServersLimit_IsRefusedWithoutSending()
    {
        Api.Limits = new LimitsDto(1024, [".md"]);
        var cut = RenderPage();

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(new byte[1025], "big.md"));

        Assert.Equal("The file is larger than 1 KB.", cut.Find("#error").TextContent.Trim());
        Assert.Empty(Api.Uploads);
    }

    [Fact]
    public void Upload_ServerRefuses_ShowsTheMessage()
    {
        Api.FailWith(nameof(IFlowchemyApi.UploadFileAsync), new ApiException("Flowchemy can read only these file types: .md, .txt.", 400));
        var cut = RenderPage();

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("data", "tool.md"));

        cut.WaitForAssertion(() => Assert.Equal("Flowchemy can read only these file types: .md, .txt.", cut.Find("#error").TextContent.Trim()));
    }

    [Fact]
    public void DeleteFile_Existing_RemovesIt()
    {
        var file = Api.AddFile(_project.Id, "notes.md", 7);
        var cut = RenderPage();

        cut.Find($"#delete-{file.Id}").Click();

        Assert.Contains($"DeleteFile {file.Id}", Api.Calls);
        Assert.Equal("No files yet.", cut.Find("#no-files").TextContent);
    }

    [Fact]
    public void DeleteFile_AlreadyGone_AsksToReload()
    {
        var file = Api.AddFile(_project.Id, "notes.md", 7);
        Api.FailWith(nameof(IFlowchemyApi.DeleteFileAsync), new ApiException("Not Found", 404));
        var cut = RenderPage();

        cut.Find($"#delete-{file.Id}").Click();

        Assert.Equal("This project or file no longer exists. Reload the page.", cut.Find("#error").TextContent.Trim());
    }

    [Fact]
    public void Load_OtherFailure_ShowsTheServersMessage()
    {
        Api.FailWith(nameof(IFlowchemyApi.GetFilesAsync), new ApiException("The server answered 500.", 500));

        var cut = RenderPage();

        Assert.Equal("The server answered 500.", cut.Find("#error").TextContent.Trim());
    }

    [Fact]
    public void Render_TopBar_LeadsBackToProjects()
    {
        var cut = RenderPage();

        var back = cut.Find("#back");
        Assert.Equal(("projects", "Back to projects"), (back.GetAttribute("href"), back.GetAttribute("aria-label")));
    }

    [Fact]
    public void Rename_Saved_ShowsTheNewName()
    {
        var dialogs = RenderHosts();
        var cut = RenderPage();
        cut.Find("#rename").Click();

        var description = dialogs.Find("#project-description");
        Assert.Equal("First try", description.GetAttribute("value") ?? description.TextContent);
        dialogs.Find("#project-name").Input("Hello Flowchemy");
        dialogs.Find("#project-save").Click();

        cut.WaitForAssertion(() => Assert.Equal("Hello Flowchemy", cut.Find("h1#name").TextContent));
        Assert.Contains("UpdateProject Hello Flowchemy|First try", Api.Calls);
    }

    [Fact]
    public void Rename_Cancelled_KeepsTheName()
    {
        var dialogs = RenderHosts();
        var cut = RenderPage();
        cut.Find("#rename").Click();

        dialogs.Find("#project-cancel").Click();

        dialogs.WaitForAssertion(() => Assert.Empty(dialogs.FindAll("#project-name")));
        Assert.Equal("Hello World", cut.Find("h1#name").TextContent);
        Assert.DoesNotContain(Api.Calls, call => call.StartsWith("UpdateProject", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProjectDialog_NoDialogService_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => Flowchemy.Web.Client.Components.ProjectDialog.ShowAsync(null!, "New project", "Create"));
    }

    private IRenderedComponent<ProjectPage> RenderPage() =>
        Render<ProjectPage>(parameters => parameters.Add(page => page.Id, _project.Id));
}
