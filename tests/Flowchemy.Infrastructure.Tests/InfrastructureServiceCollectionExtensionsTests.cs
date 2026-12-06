using System.Net;
using Flowchemy.Core.Services;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Credentials;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Network;
using Flowchemy.Infrastructure.Storage;
using Flowchemy.Infrastructure.Workspaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flowchemy.Infrastructure.Tests;

public sealed class InfrastructureServiceCollectionExtensionsTests : IDisposable
{
    private readonly TempDirectory _data = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InitializeFlowchemyStorageAsync_EmptyDataDirectory_CreatesTheDatabaseAndFolders()
    {
        await using var provider = Services().BuildServiceProvider();

        await provider.InitializeFlowchemyStorageAsync(Token);

        Assert.True(File.Exists(Path.Join(_data.Path, "flowchemy.db")));
        Assert.True(Directory.Exists(Path.Join(_data.Path, "files")));
        await using var scope = provider.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<FlowchemyDbContext>().Database.GetPendingMigrationsAsync(Token));
    }

    [Fact]
    public async Task AddFlowchemyInfrastructure_Always_RegistersEveryService()
    {
        await using var provider = Services().BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;

        Assert.Null(services.GetRequiredService<IWorkspaceContext>().WorkspaceId);
        Assert.Same(services.GetRequiredService<WorkspaceFileStore>(), services.GetRequiredService<IFileStore>());
        Assert.NotNull(services.GetRequiredService<AuditLog>());
        Assert.NotNull(services.GetRequiredService<CredentialVault>());
        Assert.NotNull(services.GetRequiredService<Flowchemy.Infrastructure.Vaults.ApiKeyVault>());
        Assert.NotNull(services.GetRequiredService<CredentialService>());
        Assert.Equal(3, services.GetRequiredService<CredentialKindRegistry>().Kinds.Count);
        Assert.Same(services.GetRequiredService<CredentialChatClientProvider>(), services.GetRequiredService<IChatClientProvider>());
        Assert.NotNull(services.GetRequiredService<OutboundRequestGuard>());
        Assert.NotNull(services.GetRequiredService<IHttpClientFactory>().CreateClient(OutboundRequestGuard.HttpClientName));
        Assert.Same(TimeProvider.System, services.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public async Task HostResolver_Localhost_ResolvesWithoutTheNetwork()
    {
        await using var provider = Services().BuildServiceProvider();

        var addresses = await provider.GetRequiredService<IHostResolver>().ResolveAsync("localhost", Token);

        Assert.Contains(addresses, IPAddress.IsLoopback);
    }

    [Fact]
    public void AddFlowchemyInfrastructure_NullServices_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => InfrastructureServiceCollectionExtensions.AddFlowchemyInfrastructure(null!));
    }

    [Fact]
    public async Task InitializeFlowchemyStorageAsync_NullServices_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => InfrastructureServiceCollectionExtensions.InitializeFlowchemyStorageAsync(null!, Token));
    }

    public void Dispose() => _data.Dispose();

    private ServiceCollection Services()
    {
        var services = new ServiceCollection();
        services.AddFlowchemyInfrastructure();
        services.Configure<StorageOptions>(options => options.DataDirectory = _data.Path);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddLogging();
        return services;
    }
}
