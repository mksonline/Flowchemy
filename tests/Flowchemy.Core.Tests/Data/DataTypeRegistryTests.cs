using Flowchemy.Core.Data;

namespace Flowchemy.Core.Tests.Data;

public sealed class DataTypeRegistryTests
{
    [Fact]
    public void Default_HasTheBuiltInTypesAndNoConverters()
    {
        var registry = DataTypeRegistry.Default;

        Assert.Same(BuiltInDataTypes.Text, registry.Find(typeof(string)));
        Assert.Same(BuiltInDataTypes.Documents, registry.Find(typeof(IReadOnlyList<Document>)));
        Assert.Null(registry.Find(typeof(int)));
        Assert.Same(BuiltInDataTypes.Text, registry.FindById("text"));
        Assert.Null(registry.FindById("table"));
        Assert.Empty(registry.Converters);
    }

    [Fact]
    public void CanLink_SameTypeOrConverter_IsTrue()
    {
        var registry = new DataTypeRegistry([BuiltInDataTypes.Text, BuiltInDataTypes.Documents], [new DocumentsToText()]);

        Assert.True(registry.CanLink("text", "text"));
        Assert.True(registry.CanLink("documents", "text"));
        Assert.False(registry.CanLink("text", "documents"));
        Assert.False(DataTypeRegistry.Default.CanLink("documents", "text"));
    }

    [Fact]
    public void Constructor_DuplicateId_Throws()
    {
        Assert.Throws<ArgumentException>(() => new DataTypeRegistry([BuiltInDataTypes.Text, new DataType("text", typeof(int), "Number")], []));
    }

    [Fact]
    public void Constructor_DuplicateClrType_Throws()
    {
        Assert.Throws<ArgumentException>(() => new DataTypeRegistry([BuiltInDataTypes.Text, new DataType("words", typeof(string), "Words")], []));
    }

    [Fact]
    public void Constructor_ConverterWithUnknownType_Throws()
    {
        Assert.Throws<ArgumentException>(() => new DataTypeRegistry([BuiltInDataTypes.Text], [new DocumentsToText()]));
        Assert.Throws<ArgumentException>(() => new DataTypeRegistry([BuiltInDataTypes.Documents], [new DocumentsToText()]));
    }

    [Fact]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new DataTypeRegistry(null!, []));
        Assert.Throws<ArgumentNullException>(() => new DataTypeRegistry([], null!));
    }

    private sealed class DocumentsToText : IDataConverter
    {
        public string FromDataType => "documents";

        public string ToDataType => "text";

        public object Convert(object value) =>
            string.Join("\n\n", ((IReadOnlyList<Document>)value).Select(document => document.Content));
    }
}
