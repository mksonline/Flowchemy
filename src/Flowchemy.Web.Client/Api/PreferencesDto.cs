namespace Flowchemy.Web.Client.Api;

/// <summary>The signed-in user's preferences, remembered on every device they sign in from (DEC-028).</summary>
/// <param name="Theme">The colour theme.</param>
/// <param name="ProjectView">Tiles or a list on the Projects page.</param>
public sealed record PreferencesDto(ThemeMode Theme, ProjectView ProjectView)
{
    /// <summary>A new user's preferences: the light theme and tiles.</summary>
    public static PreferencesDto Default { get; } = new(ThemeMode.Light, ProjectView.Tiles);
}
