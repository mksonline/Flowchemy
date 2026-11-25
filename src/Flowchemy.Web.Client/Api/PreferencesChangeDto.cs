using System.Text.Json.Serialization;

namespace Flowchemy.Web.Client.Api;

/// <summary>
/// A change to the signed-in user's preferences: only the values given change, and the server merges them into the
/// stored preferences, so a tab or device with an older copy can't undo a change it didn't make (DEC-028).
/// </summary>
/// <param name="Theme">The new theme, or <see langword="null"/> to keep it.</param>
/// <param name="ProjectView">The new Projects view, or <see langword="null"/> to keep it.</param>
/// <param name="ProjectPageSize">The new page size, one of <see cref="PreferencesDto.ProjectPageSizes"/>, or <see langword="null"/> to keep it.</param>
public sealed record PreferencesChangeDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ThemeMode? Theme = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProjectView? ProjectView = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ProjectPageSize = null)
{
    /// <summary>Applies the change to a set of preferences.</summary>
    /// <param name="preferences">The preferences before the change.</param>
    /// <returns>The preferences with the given values replaced.</returns>
    public PreferencesDto ApplyTo(PreferencesDto preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return new(Theme ?? preferences.Theme, ProjectView ?? preferences.ProjectView, ProjectPageSize ?? preferences.ProjectPageSize);
    }
}
