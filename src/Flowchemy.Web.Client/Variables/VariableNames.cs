namespace Flowchemy.Web.Client.Variables;

/// <summary>
/// The rule for variable names (R1.38, owner decision Q18): an ASCII letter or <c>_</c>, then ASCII letters, digits or
/// <c>_</c>, at most <see cref="MaxLength"/> characters. Names are unique in a workspace whatever their case, so
/// <c>Audience</c> and <c>audience</c> are the same variable.
/// </summary>
/// <remarks>
/// Shared by the browser and the server until the engine needs it in M7, when it moves to <c>Flowchemy.Core</c> with
/// the owner's OK (DEC-041).
/// </remarks>
public static class VariableNames
{
    /// <summary>The longest variable name.</summary>
    public const int MaxLength = 64;

    /// <summary>How names compare: ignoring case, as the workspace's unique index does.</summary>
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>What a valid name looks like, for messages and helper texts.</summary>
    public const string Rule = "Start with a letter or _, then use letters, digits or _ (at most 64 characters).";

    /// <summary>Whether a text is a valid variable name.</summary>
    /// <param name="name">The text to check.</param>
    /// <returns><see langword="true"/> when the name follows the rule.</returns>
    public static bool IsValid(string? name) =>
        name is { Length: > 0 and <= MaxLength } && IsStart(name[0]) && name.AsSpan(1).IndexOfAnyExcept(NameChars) < 0;

    /// <summary>Whether a character may start a name.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for an ASCII letter or <c>_</c>.</returns>
    public static bool IsStart(char c) => char.IsAsciiLetter(c) || c == '_';

    /// <summary>Whether a character may follow the first one in a name.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for an ASCII letter, digit or <c>_</c>.</returns>
    public static bool IsPart(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    private static readonly System.Buffers.SearchValues<char> NameChars =
        System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");
}
