using System.Collections.Concurrent;
using Bunit;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Pages;
using Flowchemy.Web.Client.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Flowchemy.Web.Client.Tests.Pages;

/// <summary>The project list (R1.13) and the behaviour every API page shares through <see cref="ApiPageBase"/>.</summary>
public sealed class ProjectsTests : ClientTestContext
{
    [Fact]
    public void Render_Prerendering_ShowsLoadingAndCallsNothing()
    {
        SetRendererInfo(new RendererInfo("Static", isInteractive: false));

        var cut = Render<Projects>();

        Assert.NotNull(cut.Find("#loading"));
        Assert.Empty(Api.Calls);
    }

    [Fact]
    public void Render_NoProjects_InvitesToCreateOne()
    {
        var cut = Render<Projects>();

        Assert.Equal("No projects yet. Create one above.", cut.Find("#empty").TextContent);
    }

    [Fact]
    public void Render_Projects_ListsNameDescriptionAndLink()
    {
        var project = Api.AddProject("Hello World", "First try");

        var cut = Render<Projects>();

        var item = Assert.Single(cut.FindAll(".project"));
        Assert.Contains("Hello World", item.TextContent, StringComparison.Ordinal);
        Assert.Contains("First try", item.TextContent, StringComparison.Ordinal);
        Assert.Equal($"projects/{project.Id}", item.QuerySelector("a")?.GetAttribute("href"));
    }

    [Fact]
    public async Task Search_Text_ListsOnlyMatches()
    {
        Api.AddProject("Report draft");
        Api.AddProject("Summary");
        var cut = Render<Projects>();

        await SearchAsync(cut, "report");

        Assert.Equal("GetProjects report", Api.Calls[^1]);
        Assert.Contains("Report draft", Assert.Single(cut.FindAll(".project")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_NoMatch_SaysSo()
    {
        Api.AddProject("Summary");
        var cut = Render<Projects>();

        await SearchAsync(cut, "nothing");

        Assert.Equal("No project matches the search.", cut.Find("#empty").TextContent);
    }

    [Fact]
    public void Search_OlderAnswerArrivesLast_ShowsTheNewest()
    {
        var answers = new ConcurrentQueue<TaskCompletionSource<IReadOnlyList<ProjectDto>>>();
        Api.ProjectsAnswer = (_, _) =>
        {
            var answer = new TaskCompletionSource<IReadOnlyList<ProjectDto>>();
            answers.Enqueue(answer);
            return answer.Task;
        };
        var cut = Render<Projects>();
        Assert.True(answers.TryDequeue(out var initial));
        initial.SetResult([]);
        var search = SearchField(cut);
        _ = cut.InvokeAsync(() => search.Instance.ValueChanged.InvokeAsync("a"));
        _ = cut.InvokeAsync(() => search.Instance.ValueChanged.InvokeAsync("ab"));

        // The searches run on the renderer's dispatcher; wait until both requests are pending.
        Assert.True(SpinWait.SpinUntil(() => answers.Count == 2, TimeSpan.FromSeconds(5)));
        Assert.True(answers.TryDequeue(out var older));
        Assert.True(answers.TryDequeue(out var newer));

        newer.SetResult([new ProjectDto(Api.NextId(), "Newest", null, FakeFlowchemyApi.Now, FakeFlowchemyApi.Now)]);
        older.SetResult([new ProjectDto(Api.NextId(), "Stale", null, FakeFlowchemyApi.Now, FakeFlowchemyApi.Now)]);

        cut.WaitForAssertion(() => Assert.Contains("Newest", Assert.Single(cut.FindAll(".project")).TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void Create_EmptyName_IsDisabled()
    {
        var cut = Render<Projects>();

        Assert.True(cut.Find("#create").HasAttribute("disabled"));
    }

    [Fact]
    public void Create_NameAndDescription_CreatesClearsAndReloads()
    {
        var cut = Render<Projects>();
        Field(cut, "new-name").Input("Hello World");
        Field(cut, "new-description").Change("First try");

        cut.Find("#create").Click();

        Assert.Contains("CreateProject Hello World|First try", Api.Calls);
        Assert.Equal("GetProjects ", Api.Calls[^1]);
        Assert.Contains("Hello World", Assert.Single(cut.FindAll(".project")).TextContent, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Field(cut, "new-name").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void Create_ServerRefuses_ShowsTheMessage()
    {
        Api.FailWith(nameof(IFlowchemyApi.CreateProjectAsync), new ApiException("Enter a name of 1 to 100 characters.", 400));
        var cut = Render<Projects>();
        Field(cut, "new-name").Input("x");

        cut.Find("#create").Click();

        Assert.Equal("Enter a name of 1 to 100 characters.", cut.Find("#error").TextContent.Trim());
    }

    [Fact]
    public void Rename_Saved_UpdatesTheProject()
    {
        var project = Api.AddProject("Draft", "Old");
        var cut = Render<Projects>();
        cut.Find($"#edit-{project.Id}").Click();
        Field(cut, "edit-name").Input("Final");
        Field(cut, "edit-description").Change("New");

        cut.Find("#save").Click();

        Assert.Contains("UpdateProject Final|New", Api.Calls);
        Assert.Contains("Final", Assert.Single(cut.FindAll(".project")).TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("#save"));
    }

    [Fact]
    public void Rename_Cancelled_KeepsTheProject()
    {
        var project = Api.AddProject("Draft");
        var cut = Render<Projects>();
        cut.Find($"#edit-{project.Id}").Click();

        cut.Find("#cancel").Click();

        Assert.DoesNotContain(Api.Calls, call => call.StartsWith("UpdateProject", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("#edit-name"));
    }

    [Fact]
    public void Delete_Confirmed_DeletesAndReloads()
    {
        var project = Api.AddProject("Doomed");
        var cut = Render<Projects>();
        cut.Find($"#delete-{project.Id}").Click();

        cut.Find("#confirm-delete").Click();

        Assert.Contains($"DeleteProject {project.Id}", Api.Calls);
        Assert.Equal("No projects yet. Create one above.", cut.Find("#empty").TextContent);
    }

    [Fact]
    public void Delete_Kept_DeletesNothing()
    {
        var project = Api.AddProject("Precious");
        var cut = Render<Projects>();
        cut.Find($"#delete-{project.Id}").Click();

        cut.Find("#keep").Click();

        Assert.DoesNotContain(Api.Calls, call => call.StartsWith("DeleteProject", StringComparison.Ordinal));
        Assert.NotNull(cut.Find($"#delete-{project.Id}"));
    }

    [Fact]
    public void Load_SessionExpired_LoadsTheSignInPage()
    {
        Api.FailWith(nameof(IFlowchemyApi.GetProjectsAsync), new ApiException("Unauthorized", ApiException.Unauthorized));
        Navigation.NavigateTo("projects?view=all");

        Render<Projects>();

        var navigation = Navigation.History.First();
        Assert.EndsWith("account/login?ReturnUrl=%2Fprojects%3Fview%3Dall", navigation.Uri, StringComparison.Ordinal);
        Assert.True(navigation.Options.ForceLoad);
    }

    [Fact]
    public void Load_ServerUnreachable_ShowsTheMessageInsteadOfLoading()
    {
        Api.FailWith(nameof(IFlowchemyApi.GetProjectsAsync), new ApiException("Flowchemy can't reach the server.", ApiException.Unreachable));

        var cut = Render<Projects>();

        Assert.Equal("Flowchemy can't reach the server.", cut.Find("#error").TextContent.Trim());
        Assert.Empty(cut.FindAll("#loading"));
    }

    [Fact]
    public async Task Dispose_DuringALoad_CancelsTheCallQuietly()
    {
        var started = new TaskCompletionSource();
        Task? pending = null;
        Api.ProjectsAnswer = (_, token) =>
        {
            started.SetResult();
            pending = Task.Delay(Timeout.Infinite, token);
            return pending.ContinueWith<IReadOnlyList<ProjectDto>>(_ => [], TaskScheduler.Default);
        };
        var cut = Render<Projects>();
        await started.Task;

        await DisposeComponentsAsync();
        await cut.InvokeAsync(() => { });

        Assert.True(Api.Tokens[^1].IsCancellationRequested);
        Assert.True(pending!.IsCanceled);
    }

    private static IRenderedComponent<MudTextField<string>> SearchField(IRenderedComponent<Projects> cut) =>
        cut.FindComponents<MudTextField<string>>().First(field => field.Instance.Label == "Search projects");

    private static Task SearchAsync(IRenderedComponent<Projects> cut, string text)
    {
        var search = SearchField(cut);
        return cut.InvokeAsync(() => search.Instance.ValueChanged.InvokeAsync(text));
    }
}
