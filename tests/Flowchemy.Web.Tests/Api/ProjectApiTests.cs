using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Web.Client.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flowchemy.Web.Tests.Api;

/// <summary>The project endpoints (R1.13): list with search, create with a main workflow, rename, delete.</summary>
public sealed class ProjectApiTests : IAsyncLifetime
{
    private readonly FlowchemyAppFactory _factory = new();
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync() => _client = await _factory.SignedInClientAsync("ada@flowchemy.test");

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Create_Valid_Returns201WithTheProjectAndAMainWorkflow()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.PostAsJsonAsync("api/v1/projects", new ProjectInputDto("  Hello World  ", "  First try "), ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var project = (await response.Content.ReadFromJsonAsync<ProjectDto>(ct))!;
        Assert.Equal("Hello World", project.Name);
        Assert.Equal("First try", project.Description);
        Assert.Equal($"/api/v1/projects/{project.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(DateTimeKind.Utc, project.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, project.UpdatedAt.Kind);
        await using var scope = _factory.Services.CreateAsyncScope();
        var workflow = await scope.ServiceProvider.GetRequiredService<FlowchemyDbContext>().Workflows.IgnoreQueryFilters().SingleAsync(row => row.ProjectId == project.Id, ct);
        Assert.Equal("main", workflow.WorkflowId);
        Assert.Contains("\"id\": \"main\"", workflow.Document, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', workflow.Document);
        Assert.EndsWith("}\n", workflow.Document, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_EmptyName_Is400ValidationProblem(string name)
    {
        var response = await _client.PostAsJsonAsync("api/v1/projects", new ProjectInputDto(name, null), TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, "name");
    }

    [Fact]
    public async Task Create_TooLong_Is400ValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "api/v1/projects", new ProjectInputDto(new string('n', Project.MaxNameLength + 1), new string('d', Project.MaxDescriptionLength + 1)), TestContext.Current.CancellationToken);

        var errors = await AssertProblemAsync(response, "name");
        Assert.True(errors.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task Create_MalformedJson_Is400()
    {
        using var content = new StringContent("{\"name\":", System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("api/v1/projects", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task List_WithSearch_FiltersCaseInsensitivelyNewestFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        var draft = await FlowchemyAppFactory.CreateProjectAsync(_client, "Report draft");
        var summary = await FlowchemyAppFactory.CreateProjectAsync(_client, "Summary");
        var final = await FlowchemyAppFactory.CreateProjectAsync(_client, "Final report");
        await SetUpdatedAtAsync(new() { [draft] = new DateTime(2026, 1, 1), [summary] = new DateTime(2026, 1, 2), [final] = new DateTime(2026, 1, 3) });

        var all = (await _client.GetFromJsonAsync<ProjectDto[]>("api/v1/projects", ct))!;
        var found = (await _client.GetFromJsonAsync<ProjectDto[]>("api/v1/projects?search=%20REPORT%20", ct))!;

        Assert.Equal(["Final report", "Summary", "Report draft"], all.Select(project => project.Name));
        Assert.Equal([final, draft], found.Select(project => project.Id));
    }

    [Fact]
    public async Task Update_Valid_RenamesAndClearsTheDescription()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await FlowchemyAppFactory.CreateProjectAsync(_client, "Draft");

        var response = await _client.PutAsJsonAsync($"api/v1/projects/{id}", new ProjectInputDto("Final", "  "), ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var project = (await _client.GetFromJsonAsync<ProjectDto>($"api/v1/projects/{id}", ct))!;
        Assert.Equal("Final", project.Name);
        Assert.Null(project.Description);
    }

    [Fact]
    public async Task Update_EmptyName_Is400()
    {
        var id = await FlowchemyAppFactory.CreateProjectAsync(_client, "Draft");

        var response = await _client.PutAsJsonAsync($"api/v1/projects/{id}", new ProjectInputDto("", null), TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, "name");
    }

    [Fact]
    public async Task Delete_Existing_RemovesProjectFilesAndAudits()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await FlowchemyAppFactory.CreateProjectAsync(_client, "Doomed");
        await _client.PostAsync($"api/v1/projects/{id}/files", FileApiTests.Upload("notes.md", "hi"u8.ToArray()), ct);

        var response = await _client.DeleteAsync($"api/v1/projects/{id}", ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"api/v1/projects/{id}", ct)).StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowchemyDbContext>();
        Assert.False(await db.Files.IgnoreQueryFilters().AnyAsync(ct));
        Assert.True(await db.AuditEvents.AnyAsync(row => row.Type == AuditEventTypes.ProjectDeleted && row.Subject == "Doomed", ct));
    }

    [Fact]
    public async Task Get_Missing_Is404()
    {
        var response = await _client.GetAsync($"api/v1/projects/{Guid.Empty}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Fixed timestamps, so the order doesn't depend on the clock.
    private async Task SetUpdatedAtAsync(Dictionary<Guid, DateTime> updatedAt)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowchemyDbContext>();
        foreach (var project in await db.Projects.IgnoreQueryFilters().ToListAsync(TestContext.Current.CancellationToken))
        {
            project.UpdatedAt = updatedAt[project.Id];
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    internal static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty(field, out _), $"No problem for '{field}': {errors}");
        return errors;
    }
}
