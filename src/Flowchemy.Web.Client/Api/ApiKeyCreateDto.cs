namespace Flowchemy.Web.Client.Api;

/// <summary>A new API key.</summary>
/// <param name="Name">The name (<see cref="Flowchemy.Core.References.ReferenceNames"/>); it can't change later.</param>
/// <param name="Description">An optional description, at most 200 characters on one line.</param>
/// <param name="Value">The secret value, 1 to 4000 characters; line breaks are allowed. It is never sent back.</param>
public sealed record ApiKeyCreateDto(string Name, string? Description, string Value)
{
    /// <summary>The key without its value, so that logging the request can never write the secret.</summary>
    /// <returns>The name and the description.</returns>
    public override string ToString() => $"{nameof(ApiKeyCreateDto)} {{ Name = {Name}, Description = {Description} }}";
}
