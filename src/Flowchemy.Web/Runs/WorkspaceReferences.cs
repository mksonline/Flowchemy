using Flowchemy.Engine;
using Flowchemy.Infrastructure.ApiKeys;
using Flowchemy.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Runs;

/// <summary>
/// The engine's view of the request's workspace (<see cref="IWorkspaceReferences"/>): its static variables, and its
/// API keys through <see cref="ApiKeyUsage"/>, which checks the key's hosts and limits and audits refusals.
/// </summary>
internal sealed class WorkspaceReferences(FlowchemyDbContext db, ApiKeyUsage keys) : IWorkspaceReferences
{
    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> GetVariablesAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Variables.AsNoTracking()
            .Where(row => !row.IsRuntime && row.Value != null)
            .Select(row => new { row.Name, row.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.ToDictionary(row => row.Name, row => row.Value!, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public async Task<ApiKeyGrant> UseApiKeyAsync(ApiKeyUse use, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(use);
        var result = await keys.UseAsync(use.Name, use.TargetHost, $"{use.WidgetType}.{use.Property}", cancellationToken).ConfigureAwait(false);
        return result switch
        {
            { Exists: false } => ApiKeyGrant.Missing(use.Name),
            { Value: { } value } => ApiKeyGrant.Granted(value),
            _ => ApiKeyGrant.Refused(result.Message!, result.Recommendation!),
        };
    }
}
