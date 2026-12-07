using Flowchemy.Core.References;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.DocumentStores;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Hosting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreKind = Flowchemy.Infrastructure.Data.DocumentStoreKind;

namespace Flowchemy.Web.Api;

/// <summary>
/// Document stores of the current workspace: <c>/api/v1/document-stores</c> (R1.40, owner decision Q20, DEC-043), and
/// the OneDrive sign-in's callback, <c>/oauth/onedrive</c>. Answers name a root and a path inside it, never the server's
/// path, and never a token.
/// </summary>
internal static class DocumentStoreEndpoints
{
    /// <summary>The OneDrive sign-in's callback path, registered as the app's redirect URI.</summary>
    public const string OneDriveCallbackPath = "/oauth/onedrive";

    /// <summary>
    /// The cookie that binds a OneDrive sign-in to the browser that started it: SameSite=Lax, so Microsoft's top-level
    /// redirect back carries it, and <c>__Host-</c>, so only this host sets it.
    /// </summary>
    public const string OneDriveBrowserCookie = "__Host-flowchemy-onedrive";

    /// <summary>The most stores a workspace may have.</summary>
    public const int MaxPerWorkspace = 200;

    /// <summary>Maps the document store endpoints.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    public static void MapDocumentStoreEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/document-stores/setup", Setup);
        api.MapGet("/document-stores", ListAsync);
        api.MapPost("/document-stores", CreateAsync);
        api.MapGet("/document-stores/{id:guid}", GetAsync);
        api.MapPut("/document-stores/{id:guid}", UpdateAsync);
        api.MapDelete("/document-stores/{id:guid}", DeleteAsync);
        api.MapGet("/document-stores/{id:guid}/usage", UsageAsync);
        api.MapGet("/document-stores/{id:guid}/browse", BrowseAsync);
        api.MapPost("/document-stores/{id:guid}/test", TestAsync).RequireRateLimiting(RateLimits.DocumentStore);
        api.MapGet("/document-stores/{id:guid}/connect", ConnectAsync).RequireRateLimiting(RateLimits.DocumentStore);
    }

    /// <summary>
    /// Maps the OneDrive callback. Microsoft's redirect is a cross-site navigation, so Flowchemy's SameSite=Strict cookie
    /// isn't sent: the one-time state alone says which store it is for.
    /// </summary>
    /// <param name="app">The application.</param>
    public static void MapOneDriveCallback(this WebApplication app) =>
        app.MapGet(OneDriveCallbackPath, CallbackAsync).AllowAnonymous().RequireRateLimiting(RateLimits.DocumentStore);

    private static DocumentStoreDto ToDto(DocumentStore store) => new(
        store.Id,
        store.Name,
        store.Description,
        (Client.Api.DocumentStoreKind)store.Kind,
        store.Root,
        store.Folder,
        store.IncludeSubfolders,
        store.CanAdd,
        store.FileTypeList,
        store.Kind == StoreKind.OneDrive ? store.ProtectedToken is not null : null,
        store.Account,
        ApiEndpoints.Utc(store.CreatedAt),
        ApiEndpoints.Utc(store.UpdatedAt));

    private static Ok<DocumentStoreSetupDto> Setup(DocumentStoreRoots roots, IOptions<DocumentStoreOptions> options) =>
        TypedResults.Ok(new DocumentStoreSetupDto(
            [.. roots.All.Select(root => new StoreRootDto(root.Name, root.IsNetwork))],
            options.Value.OneDrive.IsConfigured,
            options.Value.MaxFileBytes,
            StorePaths.DefaultFileTypes));

    // Name, description, kind and location: the search finds a store by where it is too.
    private static bool Matches(DocumentStore store, string text) =>
        store.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (store.Description?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
        || (store.Root?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
        || store.Folder.Contains(text, StringComparison.OrdinalIgnoreCase)
        || store.Kind.ToString().Contains(text, StringComparison.OrdinalIgnoreCase);

    private static async Task<Results<ValidationProblem, Ok<DocumentStorePageDto>>> ListAsync(
        string? search, int? page, int? pageSize, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        if (ListPaging.Validate(page, pageSize, "document stores") is { } problem)
        {
            return problem;
        }

        var text = search?.Trim();
        var matches = (await db.DocumentStores.AsNoTracking().ToListAsync(cancellationToken))
            .Where(store => string.IsNullOrEmpty(text) || Matches(store, text))
            .OrderBy(store => store.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(store => store.Id)
            .ToList();
        var (items, served, size) = ListPaging.Slice(matches, page, pageSize);
        return TypedResults.Ok(new DocumentStorePageDto([.. items.Select(ToDto)], matches.Count, served, size));
    }

    private static async Task<Results<NotFound, Ok<DocumentStoreDto>>> GetAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken) =>
        await db.DocumentStores.AsNoTracking().FirstOrDefaultAsync(store => store.Id == id, cancellationToken) is { } store
            ? TypedResults.Ok(ToDto(store))
            : TypedResults.NotFound();

    private static async Task<Results<ValidationProblem, Created<DocumentStoreDto>>> CreateAsync(
        DocumentStoreInputDto input, HttpContext context, FlowchemyDbContext db, DocumentStoreRoots roots, IOptions<DocumentStoreOptions> options,
        AuditLog audit, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var (errors, folder, types) = await ValidateAsync(input, null, db, roots, options.Value, cancellationToken);
        if (await db.DocumentStores.CountAsync(cancellationToken) >= MaxPerWorkspace)
        {
            errors["name"] = [$"A workspace may have at most {MaxPerWorkspace} document stores."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The document store has problems.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var store = new DocumentStore { Id = Guid.NewGuid(), Name = input.Name, Kind = (StoreKind)input.Kind, CreatedAt = now };
        Apply(store, input, folder, types, roots, now);
        db.DocumentStores.Add(store);
        if (await SaveAsync(AuditEventTypes.DocumentStoreCreated, store, context, db, audit, cancellationToken) is { } lost)
        {
            return lost;
        }

        return TypedResults.Created($"/api/v1/document-stores/{store.Id}", ToDto(store));
    }

    private static async Task<Results<NotFound, ValidationProblem, Ok<DocumentStoreDto>>> UpdateAsync(
        Guid id, DocumentStoreInputDto input, HttpContext context, FlowchemyDbContext db, DocumentStoreRoots roots, IOptions<DocumentStoreOptions> options,
        AuditLog audit, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var store = await db.DocumentStores.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (store is null)
        {
            return TypedResults.NotFound();
        }

        var (errors, folder, types) = await ValidateAsync(input, store, db, roots, options.Value, cancellationToken);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The document store has problems.");
        }

        Apply(store, input, folder, types, roots, timeProvider.GetUtcNow().UtcDateTime);
        if (await SaveAsync(AuditEventTypes.DocumentStoreUpdated, store, context, db, audit, cancellationToken) is { } lost)
        {
            return lost;
        }

        return TypedResults.Ok(ToDto(store));
    }

    private static async Task<Results<NotFound, NoContent>> DeleteAsync(
        Guid id, HttpContext context, FlowchemyDbContext db, AuditLog audit, CancellationToken cancellationToken)
    {
        var store = await db.DocumentStores.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (store is null)
        {
            return TypedResults.NotFound();
        }

        db.DocumentStores.Remove(store);
        await AuditAsync(AuditEventTypes.DocumentStoreDeleted, store, context, db, audit, cancellationToken);
        return TypedResults.NoContent();
    }

    // The projects whose saved workflows refer to the store in any text, for the delete confirmation (section K).
    private static async Task<Results<NotFound, Ok<UsageDto>>> UsageAsync(Guid id, FlowchemyDbContext db, CancellationToken cancellationToken)
    {
        var store = await db.DocumentStores.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        return store is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new UsageDto(await ReferenceUsage.ProjectsAsync(db, ReferenceSyntax.Store, store.Name, cancellationToken)));
    }

    private static async Task<Results<NotFound, ProblemHttpResult, Ok<StoreBrowseDto>>> BrowseAsync(
        Guid id, string? path, FlowchemyDbContext db, DocumentStoreProviders providers, CancellationToken cancellationToken)
    {
        // Tracked: a OneDrive refresh may renew the stored token.
        var store = await db.DocumentStores.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (store is null)
        {
            return TypedResults.NotFound();
        }

        try
        {
            var entries = await providers.For(store.Kind).BrowseAsync(store, path, cancellationToken);
            StorePaths.TryNormalize(path, out var folder, out _);
            return TypedResults.Ok(new StoreBrowseDto(folder, [.. entries.Select(entry => new StoreEntryDto(entry.Name, entry.Path, entry.IsFolder, entry.Size, entry.ModifiedAt))]));
        }
        catch (DocumentStoreException exception)
        {
            return Problem(exception);
        }
    }

    private static async Task<Results<NotFound, Ok<StoreTestDto>>> TestAsync(
        Guid id, FlowchemyDbContext db, DocumentStoreProviders providers, CancellationToken cancellationToken)
    {
        var store = await db.DocumentStores.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (store is null)
        {
            return TypedResults.NotFound();
        }

        var result = await providers.For(store.Kind).TestAsync(store, cancellationToken);
        return TypedResults.Ok(new StoreTestDto(result.Success, result.Message));
    }

    // A top-level navigation from the page (same-site, so signed in): it starts the sign-in and sends the browser to
    // Microsoft.
    private static async Task<Results<NotFound, ProblemHttpResult, RedirectHttpResult>> ConnectAsync(
        Guid id, HttpContext context, FlowchemyDbContext db, OneDriveConnector connector, IOptions<DocumentStoreOptions> options, CancellationToken cancellationToken)
    {
        var store = await db.DocumentStores.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (store is null)
        {
            return TypedResults.NotFound();
        }

        if (store.Kind != StoreKind.OneDrive)
        {
            return TypedResults.Problem("Only OneDrive stores connect.", statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            var request = context.Request;
            var redirectUri = options.Value.OneDrive.RedirectUri ?? $"{request.Scheme}://{request.Host}{request.PathBase}{OneDriveCallbackPath}";
            var nonce = OneDriveSignIns.Random();
            var target = connector.Begin(store, ApiEndpoints.Actor(context).UserId, redirectUri, nonce);
            context.Response.Cookies.Append(OneDriveBrowserCookie, nonce, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                MaxAge = OneDriveSignIns.Lifetime,
                IsEssential = true,
            });
            return TypedResults.Redirect(target.AbsoluteUri);
        }
        catch (DocumentStoreException exception)
        {
            return Problem(exception);
        }
    }

    // Answers with a small page that moves on to the Document Stores page by itself: a navigation started by our own
    // page carries the cookie again. No referrer leaves this page, so the code and state stay out of later requests.
    private static async Task<ContentHttpResult> CallbackAsync(
        string? state, string? code, string? error, HttpContext context, OneDriveConnector connector, CancellationToken cancellationToken)
    {
        var nonce = context.Request.Cookies[OneDriveBrowserCookie];
        context.Response.Cookies.Delete(OneDriveBrowserCookie, new CookieOptions { Secure = true, Path = "/", SameSite = SameSiteMode.Lax });
        var outcome = await connector.CompleteAsync(state, code, error, nonce, context.Connection.RemoteIpAddress?.ToString(), cancellationToken);
        var (word, text) = outcome switch
        {
            OneDriveConnectOutcome.Connected => ("connected", "OneDrive is connected."),
            OneDriveConnectOutcome.Cancelled => ("cancelled", "The OneDrive sign-in was cancelled."),
            OneDriveConnectOutcome.Expired => ("expired", "This sign-in link has expired or was already used."),
            _ => ("failed", "OneDrive couldn't be connected."),
        };
        var target = $"{context.Request.PathBase}/document-stores?onedrive={word}";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        var html = $"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><meta name="referrer" content="no-referrer"><meta http-equiv="refresh" content="0;url={target}">
            <title>OneDrive · Flowchemy</title></head>
            <body><p>{text} <a href="{target}">Back to Document Stores</a></p></body></html>
            """;
        return TypedResults.Content(html, "text/html; charset=utf-8");
    }

    private static ProblemHttpResult Problem(DocumentStoreException exception) => TypedResults.Problem(
        exception.Message,
        statusCode: exception.Error switch
        {
            DocumentStoreError.InvalidPath or DocumentStoreError.NotAllowed or DocumentStoreError.TooLarge => StatusCodes.Status400BadRequest,
            DocumentStoreError.NotFound => StatusCodes.Status404NotFound,
            DocumentStoreError.AlreadyExists or DocumentStoreError.NotConnected => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status503ServiceUnavailable,
        },
        title: "The document store can't do that.");

    private static void Apply(DocumentStore store, DocumentStoreInputDto input, string folder, IReadOnlyList<string> types, DocumentStoreRoots roots, DateTime now)
    {
        store.Name = input.Name;
        store.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        store.Root = store.Kind == StoreKind.OneDrive ? null : roots.Find(input.Root)!.Name;
        store.Folder = folder;
        store.IncludeSubfolders = input.IncludeSubfolders;
        store.CanAdd = input.CanAdd;
        store.FileTypes = string.Join(',', types);
        store.UpdatedAt = now;
    }

    private static async Task<(Dictionary<string, string[]> Errors, string Folder, IReadOnlyList<string> Types)> ValidateAsync(
        DocumentStoreInputDto input, DocumentStore? existing, FlowchemyDbContext db, DocumentStoreRoots roots, DocumentStoreOptions options, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!ReferenceNames.IsValid(input.Name))
        {
            errors["name"] = [ReferenceNames.Rule];
        }
        else if (await db.DocumentStores.AnyAsync(row => row.Name == input.Name && row.Id != (existing == null ? Guid.Empty : existing.Id), cancellationToken))
        {
            // The column compares without case, so this finds Docs for docs too.
            errors["name"] = [NameInUse(input.Name)];
        }

        var description = input.Description?.Trim();
        if (description?.Length > DocumentStore.MaxDescriptionLength)
        {
            errors["description"] = [$"Keep the description to {DocumentStore.MaxDescriptionLength} characters."];
        }
        else if (description?.Any(char.IsControl) == true)
        {
            errors["description"] = ["Keep the description on one line, without control characters."];
        }

        if (!Enum.IsDefined(input.Kind))
        {
            errors["kind"] = ["Choose a local folder, a network share or OneDrive."];
        }
        else if (existing is not null && (StoreKind)input.Kind != existing.Kind)
        {
            errors["kind"] = ["A store's kind can't change: add a new store instead."];
        }
        else if (input.Kind == Client.Api.DocumentStoreKind.OneDrive)
        {
            if (existing is null && !options.OneDrive.IsConfigured)
            {
                errors["kind"] = ["OneDrive isn't set up on this server. Ask the administrator."];
            }

            if (input.Root is not null)
            {
                errors["root"] = ["A OneDrive store has no root."];
            }
        }
        else if (roots.Find(input.Root) is not { } root)
        {
            errors["root"] = ["Choose one of the roots the administrator allows."];
        }
        else if (root.IsNetwork != (input.Kind == Client.Api.DocumentStoreKind.Network))
        {
            errors["root"] = [root.IsNetwork ? $"\"{root.Name}\" is a network share: choose the network kind." : $"\"{root.Name}\" is a local folder: choose the local kind."];
        }

        if (!StorePaths.TryNormalize(input.Folder, out var folder, out var folderProblem))
        {
            errors["folder"] = [folderProblem!];
        }
        else if (StorePaths.Names(folder).Any(StorePaths.IsHidden))
        {
            errors["folder"] = ["A store can't be a hidden folder."];
        }

        if (!StorePaths.TryParseFileTypes(input.FileTypes, out var types, out var typesProblem))
        {
            errors["fileTypes"] = [typesProblem!];
        }

        return (errors, folder, types);
    }

    private static string NameInUse(string name) => $"A document store named \"{name}\" already exists.";

    // Another request may take the name between the check and the save; the unique index refuses it, and the answer is
    // the same problem as the check's.
    private static async Task<ValidationProblem?> SaveAsync(
        string type, DocumentStore store, HttpContext context, FlowchemyDbContext db, AuditLog audit, CancellationToken cancellationToken)
    {
        try
        {
            await AuditAsync(type, store, context, db, audit, cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (DbErrors.IsUniqueViolation(exception))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [NameInUse(store.Name)] }, title: "The document store has problems.");
        }
    }

    // The audit log saves the change with its entry; the subject is the store's name.
    private static Task AuditAsync(string type, DocumentStore store, HttpContext context, FlowchemyDbContext db, AuditLog audit, CancellationToken cancellationToken)
    {
        var actor = ApiEndpoints.Actor(context);
        return audit.WriteAsync(new AuditEntry(type, actor.UserId, db.CurrentWorkspaceId, store.Name, actor.IpAddress), cancellationToken);
    }
}
