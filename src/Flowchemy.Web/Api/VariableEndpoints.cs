using System.Text.Json;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Client.Variables;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Api;

/// <summary>Variables of the current workspace: <c>/api/v1/variables</c> (R1.38, owner decision Q18), listed a page at a time.</summary>
internal static class VariableEndpoints
{
    /// <summary>The page size when a list request names none.</summary>
    public const int DefaultPageSize = 12;

    /// <summary>The largest page size a list request may ask for.</summary>
    public const int MaxPageSize = 100;

    /// <summary>Maps the variable endpoints.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    public static void MapVariableEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/variables", ListAsync);
        api.MapPost("/variables", CreateAsync);
        api.MapGet("/variables/{id:guid}", GetAsync);
        api.MapPut("/variables/{id:guid}", UpdateAsync);
        api.MapDelete("/variables/{id:guid}", DeleteAsync);
        api.MapGet("/variables/{id:guid}/usage", UsageAsync);
    }

    private static VariableDto ToDto(Variable variable) => new(
        variable.Id,
        variable.Name,
        variable.IsRuntime ? VariableKind.Runtime : VariableKind.Static,
        variable.Value,
        variable.Value is null ? null : VariableTypes.Infer(variable.Value),
        ApiEndpoints.Utc(variable.CreatedAt),
        ApiEndpoints.Utc(variable.UpdatedAt));

    private static bool Matches(Variable variable, string text) =>
        variable.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (variable.Value?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

    // A workspace's variables are few enough to filter in memory, case-insensitive for every script, like projects.
    private static async Task<Results<ValidationProblem, Ok<VariablePageDto>>> ListAsync(
        string? search, int? page, int? pageSize, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1)
        {
            errors["page"] = ["Pages are counted from 1."];
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Ask for 1 to {MaxPageSize} variables per page."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The variable list request has problems.");
        }

        var size = pageSize ?? DefaultPageSize;
        var text = search?.Trim();
        var matches = (await db.Variables.AsNoTracking().ToListAsync(cancellationToken))
            .Where(variable => string.IsNullOrEmpty(text) || Matches(variable, text))
            .OrderBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(variable => variable.Id)
            .ToList();
        var lastPage = Math.Max(1, (matches.Count + size - 1) / size);
        var served = Math.Min(page ?? 1, lastPage);
        var items = matches.Skip((served - 1) * size).Take(size).Select(ToDto).ToList();
        return TypedResults.Ok(new VariablePageDto(items, matches.Count, served, size));
    }

    private static async Task<Results<NotFound, Ok<VariableDto>>> GetAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken) =>
        await db.Variables.AsNoTracking().FirstOrDefaultAsync(variable => variable.Id == id, cancellationToken) is { } variable
            ? TypedResults.Ok(ToDto(variable))
            : TypedResults.NotFound();

    private static async Task<Results<ValidationProblem, Created<VariableDto>>> CreateAsync(
        VariableInputDto input, FlowchemyDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(input, null, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var variable = new Variable { Id = Guid.NewGuid(), Name = input.Name, CreatedAt = now };
        Apply(variable, input, now);
        db.Variables.Add(variable);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/v1/variables/{variable.Id}", ToDto(variable));
    }

    private static async Task<Results<NotFound, ValidationProblem, Ok<VariableDto>>> UpdateAsync(
        Guid id, VariableInputDto input, FlowchemyDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var variable = await db.Variables.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (variable is null)
        {
            return TypedResults.NotFound();
        }

        if (await ValidateAsync(input, id, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        Apply(variable, input, timeProvider.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(variable));
    }

    private static async Task<Results<NotFound, NoContent>> DeleteAsync(
        Guid id, HttpContext context, FlowchemyDbContext db, AuditLog audit, CancellationToken cancellationToken)
    {
        var variable = await db.Variables.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (variable is null)
        {
            return TypedResults.NotFound();
        }

        db.Variables.Remove(variable);
        var actor = ApiEndpoints.Actor(context);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.VariableDeleted, actor.UserId, db.CurrentWorkspaceId, variable.Name, actor.IpAddress), cancellationToken);
        return TypedResults.NoContent();
    }

    // The projects whose saved workflows refer to the variable in any text, for the delete confirmation (section K).
    private static async Task<Results<NotFound, Ok<VariableUsageDto>>> UsageAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        var variable = await db.Variables.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (variable is null)
        {
            return TypedResults.NotFound();
        }

        var projectIds = (await db.Workflows.AsNoTracking().Select(workflow => new { workflow.ProjectId, workflow.Document }).ToListAsync(cancellationToken))
            .Where(workflow => RefersTo(workflow.Document, variable.Name))
            .Select(workflow => workflow.ProjectId)
            .ToHashSet();
        var names = await db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id)).Select(project => project.Name).ToListAsync(cancellationToken);
        return TypedResults.Ok(new VariableUsageDto([.. names.Order(StringComparer.OrdinalIgnoreCase)]));
    }

    /// <summary>Whether any text in a stored workflow document refers to a variable.</summary>
    /// <param name="document">The workflow document's JSON.</param>
    /// <param name="name">The variable's name.</param>
    /// <returns><see langword="true"/> when a string value in the document refers to the variable.</returns>
    internal static bool RefersTo(string document, string name)
    {
        // Cheap first: most workflows have no reference at all.
        if (!VariableText.HasReferences(document))
        {
            return false;
        }

        try
        {
            using var json = JsonDocument.Parse(document);
            return RefersTo(json.RootElement, name);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool RefersTo(JsonElement element, string name) => element.ValueKind switch
    {
        JsonValueKind.String => VariableText.RefersTo(element.GetString()!, name),
        JsonValueKind.Object => element.EnumerateObject().Any(property => RefersTo(property.Value, name)),
        JsonValueKind.Array => element.EnumerateArray().Any(item => RefersTo(item, name)),
        _ => false,
    };

    private static void Apply(Variable variable, VariableInputDto input, DateTime now)
    {
        variable.Name = input.Name;
        variable.IsRuntime = input.Kind == VariableKind.Runtime;
        variable.Value = variable.IsRuntime ? null : input.Value ?? string.Empty;
        variable.UpdatedAt = now;
    }

    private static async Task<ValidationProblem?> ValidateAsync(VariableInputDto input, Guid? id, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!VariableNames.IsValid(input.Name))
        {
            errors["name"] = [VariableNames.Rule];
        }
        else if (await db.Variables.AnyAsync(row => row.Name == input.Name && row.Id != id, cancellationToken))
        {
            // The column compares without case, so this finds Audience for audience too.
            errors["name"] = [$"A variable named \"{input.Name}\" already exists."];
        }

        if (!Enum.IsDefined(input.Kind))
        {
            errors["kind"] = ["Choose static or runtime."];
        }
        else if (input.Kind == VariableKind.Runtime && input.Value is not null)
        {
            errors["value"] = ["A runtime variable has no value: a run sets it."];
        }
        else if (input.Value?.Length > Variable.MaxValueLength)
        {
            errors["value"] = [$"Keep the value to {Variable.MaxValueLength} characters."];
        }
        else if (input.Value is not null && VariableText.HasReferences(input.Value))
        {
            errors["value"] = [$"A value can't contain {VariableText.Prefix}: it always starts a variable reference, and a value can't refer to another variable."];
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(errors, title: "The variable has problems.");
    }
}
