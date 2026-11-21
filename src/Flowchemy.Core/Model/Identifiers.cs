using System.Text.RegularExpressions;

namespace Flowchemy.Core.Model;

/// <summary>The id rules of the workflow format.</summary>
internal static partial class Identifiers
{
    /// <summary>Returns whether <paramref name="value"/> is a valid workflow or widget id: lowercase letters, digits and <c>-</c>, 1 to 64 characters.</summary>
    public static bool IsValidId(string? value) => value is not null && IdPattern().IsMatch(value);

    /// <summary>Returns whether <paramref name="value"/> is a valid port id: a camelCase name of 1 to 64 letters and digits.</summary>
    public static bool IsValidPortId(string? value) => value is not null && PortIdPattern().IsMatch(value);

    [GeneratedRegex(@"^[a-z0-9-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[a-z][A-Za-z0-9]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PortIdPattern();
}
