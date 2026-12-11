using System.Reflection;
using System.Text;
using Flowchemy.Core.Catalog;
using Flowchemy.Core.Model;
using Flowchemy.Core.Serialization;
using Flowchemy.Core.Validation;
using Flowchemy.Engine;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Storage;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Hosting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Api;

/// <summary>
/// Moving projects in and out: export as <c>&lt;slug&gt;.flowchemy.json</c> (R1.31), import through the full pipeline
/// with its issue report (R1.32) and Duplicate (R1.35). Exports carry names of credentials, keys and stores, never
/// their values (R1.16).
/// </summary>
internal static class ProjectTransferEndpoints
{
    /// <summary>The application named in exports' <c>exportedBy</c>.</summary>
    private static readonly string ExportedBy = "Flowchemy " + (typeof(ProjectTransferEndpoints).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "dev");

    /// <summary>Maps the export, import and duplicate endpoints.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <param name="limits">The configured limits; an import's text may be as large as <see cref="FlowchemyLimits.ImportBytes"/>.</param>
    public static void MapProjectTransferEndpoints(this RouteGroupBuilder api, FlowchemyLimits limits)
    {
        api.MapGet("/projects/{id:guid}/export", ExportAsync);

        // JSON escaping can make the request larger than the file itself; the file's own size is checked when read.
        api.MapPost("/projects/import", ImportAsync)
            .RequireRateLimiting(RateLimits.Import)
            .WithMetadata(new RequestSizeLimitAttribute(2L * limits.ImportBytes + 1024));
        api.MapPost("/projects/{id:guid}/duplicate", DuplicateAsync);
    }

    /// <summary>The file name of an export: the project name in lowercase letters, digits and dashes.</summary>
    /// <param name="name">The project name.</param>
    /// <returns>For example <c>hello-world.flowchemy.json</c>.</returns>
    public static string FileName(string name)
    {
        var slug = new StringBuilder();
        foreach (var c in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var text = slug.ToString().Trim('-');
        text = text.Length > 60 ? text[..60].TrimEnd('-') : text;
        return (text.Length == 0 ? "project" : text) + ".flowchemy.json";
    }

    private static async Task<Results<NotFound, ProblemHttpResult, FileContentHttpResult>> ExportAsync(
        Guid id, FlowchemyDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (await db.Projects.AsNoTracking().Include(row => row.Workflows).FirstOrDefaultAsync(row => row.Id == id, cancellationToken) is not { } project)
        {
            return TypedResults.NotFound();
        }

        var workflows = new List<WorkflowDocument>();
        foreach (var row in project.Workflows.OrderBy(row => row.WorkflowId == WorkflowDocument.MainId ? 0 : 1).ThenBy(row => row.WorkflowId, StringComparer.Ordinal))
        {
            if (WorkflowSerializer.Read(row.Document).Workflow is not { } workflow)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity,
                    title: "The stored workflow can't be read.",
                    detail: $"The workflow \"{row.WorkflowId}\" was changed outside Flowchemy and has errors, so the project can't be exported.");
            }

            workflows.Add(workflow);
        }

        var document = new ProjectDocument
        {
            Schema = ProjectDocument.SchemaUrl,
            Name = project.Name,
            Description = project.Description,
            Category = project.Category,
            Configuration = ProjectConfigurations.Read(project.Configuration),
            ExportedAt = timeProvider.GetUtcNow().UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            ExportedBy = ExportedBy,
            Workflows = workflows,
        };
        return TypedResults.File(Encoding.UTF8.GetBytes(ProjectSerializer.Write(document)), "application/json", FileName(project.Name));
    }

    private static async Task<Results<ValidationProblem, Ok<ImportResultDto>>> ImportAsync(
        ImportDto input,
        HttpContext context,
        FlowchemyDbContext db,
        IWidgetCatalog catalog,
        WorkflowValidator validator,
        FlowchemyLimits limits,
        AuditLog audit,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Text))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["text"] = ["Choose a project file."] }, title: "The import has problems.");
        }

        var read = ProjectSerializer.Read(input.Text, new ProjectReadOptions { MaxBytes = limits.ImportBytes });
        var issues = read.Issues.ToList();
        if (read.Project is { } project)
        {
            if (project.Description?.Length > Project.MaxDescriptionLength)
            {
                issues.Add(ValidationIssue.Error(
                        IssueCodes.InvalidFieldValue, $"\"description\" is longer than {Project.MaxDescriptionLength} characters.", "Shorten it.")
                    .AtPath("description"));
            }

            for (var i = 0; i < project.Workflows.Count; i++)
            {
                var prefix = $"workflows[{i}].";
                issues.AddRange(validator.Validate(project.Workflows[i]).Select(issue => issue.AtPath(prefix + issue.Path)));
                issues.AddRange(await WorkflowReferences.CheckAsync(project.Workflows[i], catalog, db, IssueSeverity.Warning, prefix, cancellationToken, project.Configuration));
            }

            if (await db.Projects.CountAsync(cancellationToken) >= ProjectEndpoints.MaxPerWorkspace)
            {
                issues.Add(ValidationIssue.Error(
                    IssueCodes.InvalidFieldValue,
                    $"A workspace may have at most {ProjectEndpoints.MaxPerWorkspace} projects.",
                    "Delete some projects first."));
            }
        }

        var positions = JsonPositions.Index(input.Text);
        issues = [.. issues.Select(issue => issue.Line is null && positions.Find(issue.Path) is { } position
            ? issue with { Line = position.Line, Column = position.Column }
            : issue)];
        if (read.Project is null
            || issues.Exists(issue => issue.Severity == IssueSeverity.Error)
            || (!input.ImportAnyway && issues.Exists(issue => issue.Severity == IssueSeverity.Warning)))
        {
            return TypedResults.Ok(new ImportResultDto(null, issues));
        }

        var created = await AddProjectAsync(db, read.Project.Name, read.Project.Description, read.Project.Category, read.Project.Workflows, timeProvider, cancellationToken, read.Project.Configuration);
        var actor = ApiEndpoints.Actor(context);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.ProjectImported, actor.UserId, db.CurrentWorkspaceId, created.Name, actor.IpAddress), cancellationToken);
        return TypedResults.Ok(new ImportResultDto(ProjectEndpoints.ToDto(created, created.Workflows, catalog), issues));
    }

    private static async Task<Results<NotFound, ValidationProblem, Created<ProjectDto>>> DuplicateAsync(
        Guid id, FlowchemyDbContext db, IWidgetCatalog catalog, WorkspaceFileStore files, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var source = await db.Projects.AsNoTracking().Include(row => row.Workflows).Include(row => row.Files)
            .FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (source is null)
        {
            return TypedResults.NotFound();
        }

        var errors = new Dictionary<string, string[]>();
        await ApiEndpoints.CheckCapAsync(db.Projects, ProjectEndpoints.MaxPerWorkspace, "projects", errors, cancellationToken);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The project can't be duplicated.");
        }

        const string Suffix = " (copy)";
        var name = source.Name.Length + Suffix.Length > Project.MaxNameLength
            ? source.Name[..(Project.MaxNameLength - Suffix.Length)].TrimEnd() + Suffix
            : source.Name + Suffix;
        var workflows = source.Workflows
            .Select(row => WorkflowSerializer.Read(row.Document).Workflow)
            .OfType<WorkflowDocument>()
            .ToList();
        var copy = await AddProjectAsync(db, name, source.Description, source.Category, workflows, timeProvider, cancellationToken, ProjectConfigurations.Read(source.Configuration));

        // Files get new ids and their own content, so deleting either project leaves the other's files alone.
        var newIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in source.Files.OrderBy(file => file.CreatedAt))
        {
            Stream content;
            try
            {
                content = files.OpenRead(file);
            }
            catch (IOException)
            {
                // Content lost from the data folder: the copy's Document Loader reports the missing file, as the original's would.
                continue;
            }

            await using (content)
            {
                var added = await files.AddAsync(copy.Id, file.FileName, content, cancellationToken);
                newIds[file.Id.ToString()] = added.Id.ToString();
            }
        }

        if (newIds.Count > 0)
        {
            foreach (var row in copy.Workflows)
            {
                var workflow = WorkflowSerializer.Read(row.Document).Workflow!;
                row.Document = WorkflowSerializer.Write(WorkflowReferences.ReplaceFiles(workflow, catalog, newIds));
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.Created($"/api/v1/projects/{copy.Id}", ProjectEndpoints.ToDto(copy, copy.Workflows, catalog));
    }

    /// <summary>Adds a project with the given workflows, each stored in its canonical form.</summary>
    private static async Task<Project> AddProjectAsync(
        FlowchemyDbContext db,
        string name,
        string? description,
        string? category,
        IEnumerable<WorkflowDocument> workflows,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        ProjectConfiguration? configuration = null)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var project = new Project
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Description = ApiEndpoints.Optional(description),
            Category = ApiEndpoints.Optional(category),
            Configuration = ProjectConfigurations.Write(configuration),
            CreatedAt = now,
            UpdatedAt = now,
        };
        foreach (var workflow in workflows)
        {
            project.Workflows.Add(new ProjectWorkflow
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                WorkflowId = workflow.Id,
                Document = WorkflowSerializer.Write(workflow),
                Version = 1,
                UpdatedAt = now,
            });
        }

        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        return project;
    }
}
