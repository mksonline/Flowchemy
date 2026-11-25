using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Flowchemy.Core.Model;
using Flowchemy.Core.Serialization;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Storage;
using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Api;

/// <summary>Projects of the current workspace: <c>/api/v1/projects</c> (R1.13).</summary>
internal static class ProjectEndpoints
{
    // The canonical settings of ProjectSerializer.Write (LF line endings, relaxed escaping), so the stored text is the
    // same on every OS. Core has no workflow-level writer yet; M4 (workflow GET and PUT) consolidates this into one.
    private static readonly JsonTypeInfo<WorkflowDocument> StoredWorkflow = (JsonTypeInfo<WorkflowDocument>)new JsonSerializerOptions(FlowchemyJsonContext.Default.Options)
    {
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    }.GetTypeInfo(typeof(WorkflowDocument));

    /// <summary>Maps the project endpoints.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    public static void MapProjectEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/projects", ListAsync);
        api.MapPost("/projects", CreateAsync);
        api.MapGet("/projects/{id:guid}", GetAsync);
        api.MapPut("/projects/{id:guid}", UpdateAsync);
        api.MapDelete("/projects/{id:guid}", DeleteAsync);
    }

    private static ProjectDto ToDto(Project project) =>
        new(project.Id, project.Name, project.Description, ApiEndpoints.Utc(project.CreatedAt), ApiEndpoints.Utc(project.UpdatedAt));

    private static async Task<Ok<List<ProjectDto>>> ListAsync(string? search, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        var projects = await db.Projects.AsNoTracking().ToListAsync(cancellationToken);
        return TypedResults.Ok(projects
            .Where(project => string.IsNullOrWhiteSpace(search) || project.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(project => project.UpdatedAt)
            .Select(ToDto)
            .ToList());
    }

    private static async Task<Results<NotFound, Ok<ProjectDto>>> GetAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken) =>
        await db.Projects.AsNoTracking().FirstOrDefaultAsync(project => project.Id == id, cancellationToken) is { } project
            ? TypedResults.Ok(ToDto(project))
            : TypedResults.NotFound();

    private static async Task<Results<ValidationProblem, Created<ProjectDto>>> CreateAsync(
        ProjectInputDto input, FlowchemyDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } problem)
        {
            return problem;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var project = new Project { Id = Guid.NewGuid(), Name = input.Name.Trim(), Description = Normalize(input.Description), CreatedAt = now, UpdatedAt = now };
        project.Workflows.Add(new ProjectWorkflow
        {
            Id = Guid.NewGuid(),
            ProjectId = project.Id,
            WorkflowId = WorkflowDocument.MainId,
            Document = JsonSerializer.Serialize(new WorkflowDocument { Id = WorkflowDocument.MainId, Name = "Main" }, StoredWorkflow) + "\n",
            Version = 1,
            UpdatedAt = now,
        });
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/v1/projects/{project.Id}", ToDto(project));
    }

    private static async Task<Results<NotFound, ValidationProblem, Ok<ProjectDto>>> UpdateAsync(
        Guid id, ProjectInputDto input, FlowchemyDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (project is null)
        {
            return TypedResults.NotFound();
        }

        if (Validate(input) is { } problem)
        {
            return problem;
        }

        project.Name = input.Name.Trim();
        project.Description = Normalize(input.Description);
        project.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(project));
    }

    private static async Task<Results<NotFound, NoContent>> DeleteAsync(
        Guid id, HttpContext context, FlowchemyDbContext db, WorkspaceFileStore files, AuditLog audit, CancellationToken cancellationToken)
    {
        var project = await db.Projects.Include(row => row.Files).FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (project is null)
        {
            return TypedResults.NotFound();
        }

        var stored = project.Files.ToList();
        db.Projects.Remove(project);
        var actor = ApiEndpoints.Actor(context);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.ProjectDeleted, actor.UserId, db.CurrentWorkspaceId, project.Name, actor.IpAddress), cancellationToken);
        files.DeleteContent(stored);
        return TypedResults.NoContent();
    }

    private static ValidationProblem? Validate(ProjectInputDto input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Name?.Trim() is not { Length: > 0 and <= Project.MaxNameLength })
        {
            errors["name"] = [$"Enter a name of 1 to {Project.MaxNameLength} characters."];
        }

        if (input.Description?.Length > Project.MaxDescriptionLength)
        {
            errors["description"] = [$"Keep the description to {Project.MaxDescriptionLength} characters."];
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(errors, title: "The project has problems.");
    }

    private static string? Normalize(string? description) => string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
