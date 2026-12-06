using Flowchemy.Web.Client.Variables;

namespace Flowchemy.Web.Client.Tests.Variables;

/// <summary>
/// The <c>$var:</c> parser (owner decision Q18): references are told from plain text by the reserved sign, the name
/// runs to the first character that can't be in a name, and a sign without a valid name is an error, never text.
/// </summary>
public sealed class VariableTextTests
{
    [Fact]
    public void Tokenize_EmptyText_HasNoParts()
    {
        Assert.Empty(VariableText.Tokenize(string.Empty));
    }

    [Fact]
    public void Tokenize_PlainText_IsOneTextPart()
    {
        var token = Assert.Single(VariableText.Tokenize("Hello World, $5 and var: are plain."));

        Assert.Equal(new VariableToken(VariableTokenKind.Text, 0, 35, null), token);
    }

    [Fact]
    public void Tokenize_ReferenceInText_SplitsTextReferenceText()
    {
        var tokens = VariableText.Tokenize("Hello $var:Audience!");

        Assert.Equal(
            [
                new VariableToken(VariableTokenKind.Text, 0, 6, null),
                new VariableToken(VariableTokenKind.Reference, 6, 13, "Audience"),
                new VariableToken(VariableTokenKind.Text, 19, 1, null),
            ],
            tokens);
    }

    [Fact]
    public void Tokenize_WholeTextIsAReference_IsOneReference()
    {
        var token = Assert.Single(VariableText.Tokenize("$var:max_tokens_2"));

        Assert.Equal(new VariableToken(VariableTokenKind.Reference, 0, 17, "max_tokens_2"), token);
    }

    [Theory]
    [InlineData("$var:Name.", "Name")]
    [InlineData("$var:Name-x", "Name")]
    [InlineData("$var:Name Name", "Name")]
    [InlineData("$var:Näme", "N")]
    [InlineData("$var:_x$var:", "_x")]
    public void Tokenize_NameEndsAtTheFirstOtherCharacter(string text, string name)
    {
        Assert.Equal(name, VariableText.Tokenize(text)[0].Name);
    }

    [Fact]
    public void Tokenize_TwoReferencesSideBySide_AreTwoReferences()
    {
        var tokens = VariableText.Tokenize("$var:A$var:B");

        Assert.Equal(["A", "B"], tokens.Select(token => token.Name));
        Assert.All(tokens, token => Assert.Equal(VariableTokenKind.Reference, token.Kind));
    }

    [Theory]
    [InlineData("$VAR:Audience")]
    [InlineData("$Var:Audience")]
    public void Tokenize_SignInAnyCase_IsAReference(string text)
    {
        var token = Assert.Single(VariableText.Tokenize(text));

        Assert.Equal((VariableTokenKind.Reference, "Audience"), (token.Kind, token.Name));
    }

    [Theory]
    [InlineData("Cost: $var:", 6, 5)]
    [InlineData("$var: Audience", 0, 5)]
    [InlineData("$var:1st", 0, 8)]
    [InlineData("$var:$var:A", 0, 5)]
    public void Tokenize_SignWithoutAValidName_IsInvalidNotText(string text, int start, int length)
    {
        var invalid = Assert.Single(VariableText.Tokenize(text), token => token.Kind == VariableTokenKind.Invalid);

        Assert.Equal((start, length, (string?)null), (invalid.Start, invalid.Length, invalid.Name));
    }

    [Fact]
    public void Tokenize_NameLongerThanTheLimit_IsInvalid()
    {
        var text = "$var:" + new string('a', VariableNames.MaxLength + 1);

        var token = Assert.Single(VariableText.Tokenize(text));

        Assert.Equal((VariableTokenKind.Invalid, text.Length), (token.Kind, token.Length));
    }

    [Fact]
    public void Tokenize_Parts_CoverTheWholeText()
    {
        const string text = "a $var:B c $var: d $var:E";

        var tokens = VariableText.Tokenize(text);

        Assert.Equal(text, string.Concat(tokens.Select(token => text.Substring(token.Start, token.Length))));
    }

    [Fact]
    public void ReferencedNames_RepeatsAndCases_EachNameOnceAsFirstWritten()
    {
        Assert.Equal(["Audience", "Tone"], VariableText.ReferencedNames("$var:Audience $var:Tone $var:audience $var:1 $var:"));
    }

    [Theory]
    [InlineData("plain", false)]
    [InlineData("a $VAR: b", true)]
    [InlineData("$var:x", true)]
    public void HasReferences_FindsTheSignInAnyCase(string text, bool expected)
    {
        Assert.Equal(expected, VariableText.HasReferences(text));
    }

    [Theory]
    [InlineData("Hi $var:audience", true)]
    [InlineData("Hi $var:Audiences", false)]
    [InlineData("Hi Audience", false)]
    public void RefersTo_MatchesTheWholeNameIgnoringCase(string text, bool expected)
    {
        Assert.Equal(expected, VariableText.RefersTo(text, "Audience"));
    }

    [Theory]
    [InlineData("Audience", true)]
    [InlineData("_private", true)]
    [InlineData("max_tokens_2", true)]
    [InlineData("1st", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("has space", false)]
    [InlineData("dash-ed", false)]
    [InlineData("Näme", false)]
    public void IsValid_FollowsTheNameRule(string? name, bool expected)
    {
        Assert.Equal(expected, VariableNames.IsValid(name));
    }

    [Fact]
    public void IsValid_NameAtTheLimit_IsValidAndOneMoreIsNot()
    {
        Assert.True(VariableNames.IsValid(new string('a', VariableNames.MaxLength)));
        Assert.False(VariableNames.IsValid(new string('a', VariableNames.MaxLength + 1)));
    }

    [Theory]
    [InlineData("true", VariableType.YesNo)]
    [InlineData(" FALSE ", VariableType.YesNo)]
    [InlineData("42", VariableType.Number)]
    [InlineData("-3.5", VariableType.Number)]
    [InlineData("1e3", VariableType.Number)]
    [InlineData("3,5", VariableType.Text)]
    [InlineData("NaN", VariableType.Text)]
    [InlineData("Infinity", VariableType.Text)]
    [InlineData("yes", VariableType.Text)]
    [InlineData("", VariableType.Text)]
    [InlineData("World", VariableType.Text)]
    public void Infer_ValueGivesItsType(string value, VariableType expected)
    {
        Assert.Equal(expected, VariableTypes.Infer(value));
    }

    [Theory]
    [InlineData(VariableType.Text, "Text")]
    [InlineData(VariableType.Number, "Number")]
    [InlineData(VariableType.YesNo, "Yes/no")]
    public void Label_NamesTheType(VariableType type, string expected)
    {
        Assert.Equal(expected, VariableTypes.Label(type));
    }
}
