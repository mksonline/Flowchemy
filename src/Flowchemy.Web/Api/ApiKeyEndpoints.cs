using Flowchemy.Core.References;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Vaults;
using Flowchemy.Web.Client.Api;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Api;

/// <summary>
/// API keys of the current workspace: <c>/api/v1/api-keys</c> (R1.39, owner decision Q19, DEC-042). A value goes in
/// once, encrypted by <see cref="ApiKeyVault"/>, and never comes back out: no response, problem, log line or audit
/// entry carries it. The name can't change; the value can be replaced.
/// </summary>
internal static class ApiKeyEndpoints
{
    /// <summary>Maps the API key endpoints.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    public static void MapApiKeyEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/api-keys", ListAsync);
        api.MapPost("/api-keys", CreateAsync);
        api.MapGet("/api-keys/{id:guid}", GetAsync);
        api.MapPut("/api-keys/{id:guid}", UpdateAsync);
        api.MapDelete("/api-keys/{id:guid}", DeleteAsync);
        api.MapGet("/api-keys/{id:guid}/usage", UsageAsync);
    }

    private static ApiKeyDto ToDto(ApiKey key) => new(
        key.Id, key.Name, key.Description, ApiEndpoints.Utc(key.CreatedAt), ApiEndpoints.Utc(key.UpdatedAt), ApiEndpoints.Utc(key.ValueSetAt));

    // Only the name and the description are searched: the value is never read to list keys.
    private static bool Matches(ApiKey key, string text) =>
        key.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (key.Description?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

    private static async Task<Results<ValidationProblem, Ok<ApiKeyPageDto>>> ListAsync(
        string? search, int? page, int? pageSize, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        if (ListPaging.Validate(page, pageSize, "API keys") is { } problem)
        {
            return problem;
        }

        var text = search?.Trim();
        var matches = (await db.ApiKeys.AsNoTracking().ToListAsync(cancellationToken))
            .Where(key => string.IsNullOrEmpty(text) || Matches(key, text))
            .OrderBy(key => key.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(key => key.Id)
            .ToList();
        var (items, served, size) = ListPaging.Slice(matches, page, pageSize);
        return TypedResults.Ok(new ApiKeyPageDto([.. items.Select(ToDto)], matches.Count, served, size));
    }

    private static async Task<Results<NotFound, Ok<ApiKeyDto>>> GetAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken) =>
        await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(key => key.Id == id, cancellationToken) is { } key
            ? TypedResults.Ok(ToDto(key))
            : TypedResults.NotFound();

    private static async Task<Results<ValidationProblem, Created<ApiKeyDto>>> CreateAsync(
        ApiKeyCreateDto input, HttpContext context, FlowchemyDbContext db, ApiKeyVault vault, AuditLog audit, TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!ReferenceNames.IsValid(input.Name))
        {
            errors["name"] = [ReferenceNames.Rule];
        }
        else if (await db.ApiKeys.AnyAsync(row => row.Name == input.Name, cancellationToken))
        {
            // The column compares without case, so this finds OpenAIKey for openaikey too.
            errors["name"] = [NameInUse(input.Name)];
        }

        CheckDescription(input.Description, errors);
        CheckValue(input.Value, errors);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The API key has problems.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var key = new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = input.Name,
            Description = Clean(input.Description),
            ProtectedValue = vault.Protect(input.Value),
            CreatedAt = now,
            UpdatedAt = now,
            ValueSetAt = now,
        };
        db.ApiKeys.Add(key);
        try
        {
            await AuditAsync(AuditEventTypes.ApiKeyCreated, key, context, db, audit, cancellationToken);
        }
        catch (DbUpdateException exception) when (DbErrors.IsUniqueViolation(exception))
        {
            // Another request created the name between the check and the save.
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [NameInUse(input.Name)] }, title: "The API key has problems.");
        }

        return TypedResults.Created($"/api/v1/api-keys/{key.Id}", ToDto(key));
    }

    private static async Task<Results<NotFound, ValidationProblem, Ok<ApiKeyDto>>> UpdateAsync(
        Guid id, ApiKeyUpdateDto input, HttpContext context, FlowchemyDbContext db, ApiKeyVault vault, AuditLog audit, TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (key is null)
        {
            return TypedResults.NotFound();
        }

        var errors = new Dictionary<string, string[]>();
        CheckDescription(input.Description, errors);
        if (input.Value is not null)
        {
            CheckValue(input.Value, errors);
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The API key has problems.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        key.Description = Clean(input.Description);
        if (input.Value is not null)
        {
            key.ProtectedValue = vault.Protect(input.Value);
            key.ValueSetAt = now;
        }

        key.UpdatedAt = now;
        await AuditAsync(AuditEventTypes.ApiKeyUpdated, key, context, db, audit, cancellationToken);
        return TypedResults.Ok(ToDto(key));
    }

    private static async Task<Results<NotFound, NoContent>> DeleteAsync(
        Guid id, HttpContext context, FlowchemyDbContext db, AuditLog audit, CancellationToken cancellationToken)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (key is null)
        {
            return TypedResults.NotFound();
        }

        db.ApiKeys.Remove(key);
        await AuditAsync(AuditEventTypes.ApiKeyDeleted, key, context, db, audit, cancellationToken);
        return TypedResults.NoContent();
    }

    // The projects whose saved workflows refer to the key in any text, for the delete confirmation (section K).
    private static async Task<Results<NotFound, Ok<UsageDto>>> UsageAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        var key = await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        return key is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new UsageDto(await ReferenceUsage.ProjectsAsync(db, ReferenceSyntax.ApiKey, key.Name, cancellationToken)));
    }

    // The audit log saves the change with its entry: the subject is the key's name, never its value.
    private static Task AuditAsync(string type, ApiKey key, HttpContext context, FlowchemyDbContext db, AuditLog audit, CancellationToken cancellationToken)
    {
        var actor = ApiEndpoints.Actor(context);
        return audit.WriteAsync(new AuditEntry(type, actor.UserId, db.CurrentWorkspaceId, key.Name, actor.IpAddress), cancellationToken);
    }

    private static string NameInUse(string name) => $"An API key named \"{name}\" already exists.";

    private static string? Clean(string? description) => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static void CheckDescription(string? description, Dictionary<string, string[]> errors)
    {
        var text = Clean(description);
        if (text?.Length > ApiKey.MaxDescriptionLength)
        {
            errors["description"] = [$"Keep the description to {ApiKey.MaxDescriptionLength} characters."];
        }
        else if (text?.Any(char.IsControl) == true)
        {
            errors["description"] = ["Keep the description on one line, without control characters."];
        }
    }

    // The messages never repeat the value. Line breaks and tabs are allowed (PEM keys, JSON), other control characters
    // are not: no secret needs them, and they are how header injection starts.
    private static void CheckValue(string? value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors["value"] = ["Type the key's value."];
        }
        else if (value.Length > ApiKey.MaxValueLength)
        {
            errors["value"] = [$"Keep the value to {ApiKey.MaxValueLength} characters."];
        }
        else if (value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
        {
            errors["value"] = ["The value can have line breaks and tabs, but no other control characters."];
        }
    }
}
