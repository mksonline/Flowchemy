namespace Flowchemy.Web.Client.Api;

/// <summary>Where a variable is used: the projects whose saved workflows refer to it.</summary>
/// <param name="Projects">The projects' names, in name order.</param>
public sealed record VariableUsageDto(IReadOnlyList<string> Projects);
