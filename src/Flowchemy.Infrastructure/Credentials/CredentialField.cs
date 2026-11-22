namespace Flowchemy.Infrastructure.Credentials;

/// <summary>A field of a credential kind, shown in the credential form.</summary>
/// <param name="Id">The field id, the key in the stored settings or secrets, for example <c>baseUrl</c>.</param>
/// <param name="Label">The label shown in the form.</param>
public sealed record CredentialField(string Id, string Label)
{
    /// <summary>Whether the value is a secret: encrypted at rest, write-only through the API and never displayed.</summary>
    public bool Secret { get; init; }

    /// <summary>Whether the field needs a value.</summary>
    public bool Required { get; init; }

    /// <summary>A hint shown in the empty field.</summary>
    public string? Placeholder { get; init; }

    /// <summary>The value a new credential starts with.</summary>
    public string? DefaultValue { get; init; }

    /// <summary>An optional explanation shown with the field.</summary>
    public string? Description { get; init; }
}
