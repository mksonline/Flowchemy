namespace Flowchemy.Infrastructure.Data;

/// <summary>
/// A workspace API key (R1.39, owner decision Q19, DEC-042): a secret that widgets refer to as <c>$api:Name</c>. Its
/// value is stored only encrypted (<see cref="Vaults.ApiKeyVault"/>) and never leaves the server; the name can't
/// change, the value can be replaced.
/// </summary>
public sealed class ApiKey : IWorkspaceOwned
{
    /// <summary>The longest name; the name rule lives with the reference parser.</summary>
    public const int MaxNameLength = 64;

    /// <summary>The longest description.</summary>
    public const int MaxDescriptionLength = 200;

    /// <summary>The longest value, in characters, before encryption.</summary>
    public const int MaxValueLength = 4000;

    /// <summary>The key id.</summary>
    public Guid Id { get; set; }

    /// <inheritdoc />
    public Guid WorkspaceId { get; set; }

    /// <summary>The name, unique in the workspace whatever its case (the column compares without case).</summary>
    public required string Name { get; set; }

    /// <summary>An optional description, not secret, to tell keys apart.</summary>
    public string? Description { get; set; }

    /// <summary>The value, encrypted by <see cref="Vaults.ApiKeyVault"/>.</summary>
    public required string ProtectedValue { get; set; }

    /// <summary>When the key was created (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>When the key last changed, its description or its value (UTC).</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>When the value was last set (UTC).</summary>
    public DateTime ValueSetAt { get; set; }
}
