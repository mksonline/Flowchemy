using System.Security.Claims;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Web.Hosting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Flowchemy.Web.Api;

/// <summary>Maps the JSON API under <c>/api/v1</c> and the account endpoints, with their shared rules.</summary>
internal static class ApiEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1</c>: authenticated (fallback policy), antiforgery-checked on every state-changing request, and
    /// limited to <see cref="FlowchemyLimits.JsonBytes"/> per request unless an endpoint says otherwise.
    /// </summary>
    /// <param name="app">The application.</param>
    public static void MapFlowchemyApi(this WebApplication app)
    {
        var limits = app.Services.GetRequiredService<FlowchemyLimits>();
        var api = app.MapGroup("/api/v1")
            .RequireAuthorization()
            .AddEndpointFilter(RequireAntiforgeryAsync)
            .WithMetadata(new RequestSizeLimitAttribute(limits.JsonBytes));
        api.MapProjectEndpoints();
        api.MapFileEndpoints(limits);
        api.MapCredentialEndpoints();
        api.MapVariableEndpoints();
        api.MapApiKeyEndpoints();
        api.MapDocumentStoreEndpoints();
        api.MapLimitsEndpoints();
        api.MapPreferencesEndpoints();
        api.MapAccountApiEndpoints();
        app.MapOneDriveCallback();
    }

    /// <summary>Maps sign-out: a form post with its antiforgery token.</summary>
    /// <param name="app">The application.</param>
    public static void MapAccountEndpoints(this WebApplication app) =>
        app.MapPost(AccountPages.LogoutPath, async (SignInManager<Infrastructure.Data.FlowchemyUser> signIn) =>
            {
                await signIn.SignOutAsync();
                return TypedResults.LocalRedirect("~" + AccountPages.LoginPath);
            })
            .AddEndpointFilter(RequireAntiforgeryAsync);

    /// <summary>
    /// Marks a time read from the database as UTC, which it is: SQLite gives it back without a kind, and the JSON
    /// should say <c>Z</c> so clients don't take it for local time.
    /// </summary>
    /// <param name="value">A UTC time from the database.</param>
    /// <returns>The same time with <see cref="DateTimeKind.Utc"/>.</returns>
    public static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Who makes the request, for the audit log.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The user id and client address.</returns>
    public static AuditActor Actor(HttpContext context) =>
        new(context.User.FindFirstValue(ClaimTypes.NameIdentifier), context.Connection.RemoteIpAddress?.ToString());

    private static async ValueTask<object?> RequireAntiforgeryAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
            && !await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The request is missing its antiforgery token.",
                detail: "Reload the page and try again.");
        }

        return await next(context);
    }
}
