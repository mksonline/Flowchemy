using Flowchemy.Core.Services;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Credentials;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Network;
using Flowchemy.Infrastructure.Storage;
using Flowchemy.Infrastructure.Workspaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Flowchemy.Infrastructure;

/// <summary>Registers Flowchemy's infrastructure with dependency injection.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Adds the database (SQLite in the data directory), the credential vault, kinds and service, the chat client
    /// provider (as <see cref="IChatClientProvider"/>), the workspace file store (as <see cref="IFileStore"/>), the
    /// outbound request guard with its guarded <see cref="HttpClient"/>, and the audit log.
    /// The host configures <see cref="StorageOptions"/> and <see cref="NetworkOptions"/>, registers Data Protection
    /// (for the vault) and replaces the default <see cref="IWorkspaceContext"/>, which has no workspace.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddFlowchemyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<StorageOptions>();
        services.AddOptions<NetworkOptions>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IWorkspaceContext>(_ => FixedWorkspaceContext.None);
        services.AddDbContext<FlowchemyDbContext>((provider, options) =>
            options.UseSqlite(provider.GetRequiredService<IOptions<StorageOptions>>().Value.ConnectionString));

        services.TryAddSingleton<CredentialVault>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICredentialKind, EchoCredentialKind>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICredentialKind, OllamaCredentialKind>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICredentialKind, OpenAICompatibleCredentialKind>());
        services.TryAddSingleton<CredentialKindRegistry>();
        services.TryAddScoped<CredentialService>();
        services.TryAddScoped<CredentialChatClientProvider>();
        services.TryAddScoped<IChatClientProvider>(provider => provider.GetRequiredService<CredentialChatClientProvider>());
        services.TryAddScoped<WorkspaceFileStore>();
        services.TryAddScoped<IFileStore>(provider => provider.GetRequiredService<WorkspaceFileStore>());
        services.TryAddScoped<AuditLog>();

        services.TryAddSingleton<IHostResolver, SystemHostResolver>();
        services.TryAddSingleton<OutboundRequestGuard>();
        services.AddHttpClient(OutboundRequestGuard.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(5))
            .ConfigurePrimaryHttpMessageHandler(provider => provider.GetRequiredService<OutboundRequestGuard>().CreateHandler());
        return services;
    }

    /// <summary>Creates the data directory and brings the database up to date. Call it once at startup.</summary>
    /// <param name="services">The application's root service provider.</param>
    /// <param name="cancellationToken">Cancels the migration.</param>
    /// <returns>A task that completes when the database is ready.</returns>
    public static async Task InitializeFlowchemyStorageAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var storage = services.GetRequiredService<IOptions<StorageOptions>>().Value;
        Directory.CreateDirectory(storage.FilesDirectory);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FlowchemyDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
