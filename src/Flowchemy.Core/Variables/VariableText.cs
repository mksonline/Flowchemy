namespace Flowchemy.Core.Variables;

/// <summary>
/// Finds variable references in text (owner decision Q18): <c>$var:</c> followed by a variable name, such as
/// <c>Hello $var:Audience!</c>. The name runs to the first character that can't be part of a name
/// (<see cref="VariableNames"/>). <c>$var:</c> is reserved, whatever its case: it always starts a reference, there is
/// no escape, and a <c>$var:</c> without a valid name after it is an <see cref="VariableTokenKind.Invalid"/> reference,
/// never plain text.
/// </summary>
/// <remarks>
/// One parser for the browser (the Variables page), the server (where a variable is used) and, from M7, the engine that
/// fills references in, so the syntax can't drift (DEC-041).
/// </remarks>
public static class VariableText
{
    /// <summary>The sign that starts a variable reference.</summary>
    public const string Prefix = "$var:";

    /// <summary>Splits text into plain text, references and invalid references, in order.</summary>
    /// <param name="text">The text, such as a widget's property value.</param>
    /// <returns>The parts, which together cover the whole text; none when the text is empty.</returns>
    public static IReadOnlyList<VariableToken> Tokenize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = new List<VariableToken>();
        var textStart = 0;
        var at = text.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
        while (at >= 0)
        {
            if (at > textStart)
            {
                tokens.Add(new VariableToken(VariableTokenKind.Text, textStart, at - textStart, null));
            }

            var nameStart = at + Prefix.Length;
            var nameEnd = nameStart;
            while (nameEnd < text.Length && VariableNames.IsPart(text[nameEnd]))
            {
                nameEnd++;
            }

            var name = text[nameStart..nameEnd];
            tokens.Add(VariableNames.IsValid(name)
                ? new VariableToken(VariableTokenKind.Reference, at, nameEnd - at, name)
                : new VariableToken(VariableTokenKind.Invalid, at, nameEnd - at, null));
            textStart = nameEnd;
            at = text.IndexOf(Prefix, textStart, StringComparison.OrdinalIgnoreCase);
        }

        if (textStart < text.Length)
        {
            tokens.Add(new VariableToken(VariableTokenKind.Text, textStart, text.Length - textStart, null));
        }

        return tokens;
    }

    /// <summary>The names a text refers to, each once (ignoring case), in the order they first appear.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The names as first written; empty when the text has no valid reference.</returns>
    public static IReadOnlyList<string> ReferencedNames(string text) =>
        [.. Tokenize(text).Where(token => token.Kind == VariableTokenKind.Reference).Select(token => token.Name!).Distinct(VariableNames.Comparer)];

    /// <summary>Whether a text has a <c>$var:</c> sign at all, valid or not.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the text contains <see cref="Prefix"/> in any case.</returns>
    public static bool HasReferences(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains(Prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a text refers to a variable by name, ignoring case.</summary>
    /// <param name="text">The text.</param>
    /// <param name="name">The variable's name.</param>
    /// <returns><see langword="true"/> when one of the text's references names the variable.</returns>
    public static bool RefersTo(string text, string name) =>
        HasReferences(text) && ReferencedNames(text).Contains(name, VariableNames.Comparer);
}

/// <summary>What a part of a text is (<see cref="VariableText.Tokenize"/>).</summary>
public enum VariableTokenKind
{
    /// <summary>Plain text.</summary>
    Text,

    /// <summary>A reference to a variable: <c>$var:</c> and a valid name.</summary>
    Reference,

    /// <summary>A <c>$var:</c> sign without a valid name after it, such as <c>$var:</c> alone or <c>$var:1st</c>: an error.</summary>
    Invalid,
}

/// <summary>A part of a text (<see cref="VariableText.Tokenize"/>).</summary>
/// <param name="Kind">What the part is.</param>
/// <param name="Start">Where the part starts in the text.</param>
/// <param name="Length">How many characters the part has; for a reference, the sign and the name.</param>
/// <param name="Name">The variable's name, as written, for a <see cref="VariableTokenKind.Reference"/>; otherwise <see langword="null"/>.</param>
public readonly record struct VariableToken(VariableTokenKind Kind, int Start, int Length, string? Name);
