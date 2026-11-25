namespace Flowchemy.Web.Client.Api;

/// <summary>The signed-in user's preferences, remembered on every device they sign in from (DEC-028).</summary>
/// <param name="Theme">The colour theme.</param>
/// <param name="ProjectView">Tiles or a list on the Projects page.</param>
/// <param name="ProjectPageSize">Projects per page: one of <see cref="ProjectPageSizes"/>.</param>
public sealed record PreferencesDto(ThemeMode Theme, ProjectView ProjectView, int ProjectPageSize)
{
    /// <summary>The page sizes the Projects page offers; the server refuses others.</summary>
    public static IReadOnlyList<int> ProjectPageSizes { get; } = [6, 12, 24];

    /// <summary>A new user's preferences: the light theme and tiles, 6 per page.</summary>
    public static PreferencesDto Default { get; } = new(ThemeMode.Light, ProjectView.Tiles, 6);
}
