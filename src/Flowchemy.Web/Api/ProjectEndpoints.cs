using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Flowchemy.Core.Catalog;
using Flowchemy.Core.Model;
using Flowchemy.Core.Serialization;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Storage;
using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Api;

/// <summary>Projects of the current workspace: <c>/api/v1/projects</c> (R1.13), listed a page at a time (DEC-029).</summary>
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

    private static ProjectDto ToDto(Project project, IEnumerable<ProjectWorkflow> workflows, IWidgetCatalog catalog) => new(
        project.Id,
        project.Name,
        project.Description,
        ApiEndpoints.Utc(project.CreatedAt),
        ApiEndpoints.Utc(project.UpdatedAt),
        ProjectWidgets.Of(workflows, catalog),
        project.Category);

    private static bool Matches(Project project, string text) =>
        project.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (project.Description?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
        || (project.Category?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

    // The workspace's projects are few enough to filter in memory (case-insensitive for every script, unlike SQLite);
    // only the served page's workflows are loaded, to list the widgets each project uses.
    private static async Task<Results<ValidationProblem, Ok<ProjectPageDto>>> ListAsync(
        string? search, int? page, int? pageSize, FlowchemyDbContext db, IWidgetCatalog catalog, CancellationToken cancellationToken)
    {
        if (ListPaging.Validate(page, pageSize, "projects") is { } problem)
        {
            return problem;
        }

        var text = search?.Trim();
        var matches = (await db.Projects.AsNoTracking().ToListAsync(cancellationToken))
            .Where(project => string.IsNullOrEmpty(text) || Matches(project, text))
            .OrderByDescending(project => project.UpdatedAt)
            .ThenBy(project => project.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(project => project.Id)
            .ToList();
        var (items, served, size) = ListPaging.Slice(matches, page, pageSize);
        var ids = items.Select(project => project.Id).ToList();
        var workflows = (await db.Workflows.AsNoTracking().Where(workflow => ids.Contains(workflow.ProjectId)).ToListAsync(cancellationToken))
            .ToLookup(workflow => workflow.ProjectId);
        return TypedResults.Ok(new ProjectPageDto([.. items.Select(project => ToDto(project, workflows[project.Id], catalog))], matches.Count, served, size));
    }

    private static async Task<Results<NotFound, Ok<ProjectDto>>> GetAsync(Guid id, FlowchemyDbContext db, IWidgetCatalog catalog, CancellationToken cancellationToken) =>
        await db.Projects.AsNoTracking().Include(row => row.Workflows).FirstOrDefaultAsync(project => project.Id == id, cancellationToken) is { } project
            ? TypedResults.Ok(ToDto(project, project.Workflows, catalog))
            : TypedResults.NotFound();

    private static async Task<Results<ValidationProblem, Created<ProjectDto>>> CreateAsync(
        ProjectInputDto input, FlowchemyDbContext db, IWidgetCatalog catalog, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } problem)
        {
            return problem;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var project = new Project
        {
            Id = Guid.NewGuid(),
            Name = input.Name.Trim(),
            Description = Normalize(input.Description),
            Category = Normalize(input.Category),
            CreatedAt = now,
            UpdatedAt = now,
        };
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
        return TypedResults.Created($"/api/v1/projects/{project.Id}", ToDto(project, project.Workflows, catalog));
    }

    private static async Task<Results<NotFound, ValidationProblem, Ok<ProjectDto>>> UpdateAsync(
        Guid id, ProjectInputDto input, FlowchemyDbContext db, IWidgetCatalog catalog, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var project = await db.Projects.Include(row => row.Workflows).FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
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
        project.Category = Normalize(input.Category);
        project.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(project, project.Workflows, catalog));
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

        if (input.Category?.Trim().Length > Project.MaxCategoryLength)
        {
            errors["category"] = [$"Keep the category to {Project.MaxCategoryLength} characters."];
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(errors, title: "The project has problems.");
    }

    // Blank text is stored as no value.
    private static string? Normalize(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
