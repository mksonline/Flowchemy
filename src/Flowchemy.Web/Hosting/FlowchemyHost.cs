using System.Threading.RateLimiting;
using Flowchemy.Core.Catalog;
using Flowchemy.Core.Services;
using Flowchemy.Engine;
using Flowchemy.Infrastructure;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Network;
using Flowchemy.Infrastructure.Storage;
using Flowchemy.Infrastructure.Workspaces;
using Flowchemy.Web.Api;
using Flowchemy.Web.Client;
using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Components;
using Flowchemy.Widgets.Inputs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace Flowchemy.Web.Hosting;

/// <summary>The composition root: every service and the request pipeline of the Flowchemy server.</summary>
internal static class FlowchemyHost
{
    /// <summary>Registers every service, reading <c>Flowchemy:*</c> configuration.</summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The builder, for chaining.</returns>
    public static WebApplicationBuilder AddFlowchemy(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;
        var dataDirectory = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, configuration["Flowchemy:DataDirectory"] ?? "App_Data"));
        var limits = configuration.GetSection("Flowchemy:Limits").Get<FlowchemyLimits>() ?? new FlowchemyLimits();
        services.AddSingleton(limits);
        services.Configure<StorageOptions>(options => options.DataDirectory = dataDirectory);
        services.Configure<NetworkOptions>(configuration.GetSection("Flowchemy:Network"));

        // Domain: workspace-scoped infrastructure, widgets, engine and document parsers.
        services.AddHttpContextAccessor();
        services.AddScoped<IWorkspaceContext, HttpWorkspaceContext>();
        services.AddFlowchemyInfrastructure();
        services.AddFlowchemyWidgets(typeof(TextInputWidget).Assembly);
        services.AddFlowchemyEngine(new EngineOptions
        {
            MaxWidgetsPerRun = limits.MaxWidgetsPerRun,
            WidgetTimeoutSeconds = limits.WidgetTimeoutSeconds,
            MaxPreviewLength = limits.MaxPreviewLength,
        });
        services.AddSingleton<IDocumentParser, PlainTextDocumentParser>();
        services.AddSingleton<DocumentParserRegistry>();

        // Identity: local accounts, 12+ character passwords, 15-minute lockout after 5 failures (R1.6).
        services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Join(dataDirectory, "keys"))).SetApplicationName("Flowchemy");
        services.AddIdentityCore<FlowchemyUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<FlowchemyDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<WorkspaceClaimsPrincipalFactory>();
        services.AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();
        // Cookies are Secure in every environment: Flowchemy only serves HTTPS (owner decision Q9, DEC-027).
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "Flowchemy.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.LoginPath = AccountPages.LoginPath;
            options.AccessDeniedPath = AccountPages.AccessDeniedPath;
            options.Events.OnRedirectToLogin = context => ApiAwareRedirect(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => ApiAwareRedirect(context, StatusCodes.Status403Forbidden);
        });
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddAntiforgery(options =>
        {
            options.HeaderName = FlowchemyApi.AntiforgeryHeader;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });

        // Pages: global WebAssembly interactivity; account pages stay static (DEC-002, spike S2).
        services.AddRazorComponents().AddInteractiveWebAssemblyComponents().AddAuthenticationStateSerialization();
        services.AddCascadingAuthenticationState();
        services.AddFlowchemyClient(new Uri("http://localhost/"));

        services.AddProblemDetails();
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.MaxDepth = 64);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            foreach (var policy in RateLimits.All)
            {
                options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.SensitiveRequestsPerMinute, Window = TimeSpan.FromMinutes(1) }));
            }
        });

        services.AddSingleton<SetupState>();
        services.AddScoped<SetupService>();
        services.AddScoped<UserPreferences>();
        return builder;
    }

    /// <summary>
    /// Builds the request pipeline: HTTPS, hardening, first-run, authentication, endpoints and pages. Plain HTTP only
    /// redirects to HTTPS, in every environment (DEC-027); HSTS stays out of Development, because browsers would apply
    /// it to every app on <c>localhost</c>.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The application, for chaining.</returns>
    public static WebApplication UseFlowchemy(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.UseWebAssemblyDebugging();
        }
        else
        {
            app.UseExceptionHandler();
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseStatusCodePages();
        app.UseMiddleware<FirstRunMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.UseAntiforgery();

        app.MapStaticAssets().AllowAnonymous();
        app.MapGet("/healthz", () => TypedResults.Text("ok")).AllowAnonymous();
        app.MapAccountEndpoints();
        app.MapFlowchemyApi();
        app.MapRazorComponents<App>()
            .AddInteractiveWebAssemblyRenderMode()
            .AddAdditionalAssemblies(typeof(Routes).Assembly);
        return app;
    }

    // API callers get a status code; pages get the sign-in or access-denied page.
    private static Task ApiAwareRedirect(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = status;
        }
        else
        {
            context.Response.Redirect(context.RedirectUri);
        }

        return Task.CompletedTask;
    }
}
