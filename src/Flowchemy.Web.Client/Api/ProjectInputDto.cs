namespace Flowchemy.Web.Client.Api;

/// <summary>A project's name and description, to create or change it.</summary>
/// <param name="Name">The name, 1 to 100 characters.</param>
/// <param name="Description">An optional description, at most 2000 characters.</param>
public sealed record ProjectInputDto(string Name, string? Description);
