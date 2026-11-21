namespace Flowchemy.Core.Data;

/// <summary>The data types every Flowchemy installation has.</summary>
public static class BuiltInDataTypes
{
    /// <summary><c>text</c>: a <see cref="string"/>.</summary>
    public static DataType Text { get; } = new("text", typeof(string), "Text");

    /// <summary><c>documents</c>: a list of <see cref="Document"/>s.</summary>
    public static DataType Documents { get; } = new("documents", typeof(IReadOnlyList<Document>), "Documents");
}
