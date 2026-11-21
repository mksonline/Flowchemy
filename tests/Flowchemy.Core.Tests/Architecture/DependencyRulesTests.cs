using System.Reflection;
using Flowchemy.Core.Widgets;

namespace Flowchemy.Core.Tests.Architecture;

/// <summary>
/// The dependency rules of <c>docs/ARCHITECTURE.md</c> §2, checked on the compiled assemblies (DEC-018). Each
/// milestone that adds a project adds its row here.
/// </summary>
public sealed class DependencyRulesTests
{
    private static readonly Dictionary<string, Func<string, bool>> AllowedReferences = new(StringComparer.Ordinal)
    {
        // Core stays WASM-safe: the BCL and Microsoft.Extensions abstractions only; no ASP.NET Core, EF Core, UI or provider SDKs.
        ["Flowchemy.Core"] = name => IsBaseClassLibrary(name) || IsExtensionsAbstraction(name),

        // The test kit builds on Core (and Engine, once it exists) and may use Microsoft.Extensions implementations.
        ["Flowchemy.TestKit"] = name =>
            IsBaseClassLibrary(name) || name == "Flowchemy.Core" || name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal),
    };

    public static TheoryData<string> Projects => new(AllowedReferences.Keys);

    [Theory]
    [MemberData(nameof(Projects))]
    public void Project_References_OnlyWhatTheRulesAllow(string project)
    {
        var references = Assembly.Load(project).GetReferencedAssemblies().Select(reference => reference.Name!).ToList();

        Assert.NotEmpty(references);
        Assert.DoesNotContain(references, name => !AllowedReferences[project](name));
    }

    [Theory]
    [InlineData("Microsoft.AspNetCore.Http")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("MudBlazor")]
    [InlineData("OllamaSharp")]
    [InlineData("Microsoft.Extensions.AI.OpenAI")]
    [InlineData("Microsoft.Extensions.DependencyInjection")]
    public void CoreRule_ServerUiAndProviderAssemblies_AreRefused(string assembly)
    {
        Assert.False(AllowedReferences["Flowchemy.Core"](assembly));
    }

    [Fact]
    public void CorePublicClasses_AreSealedAbstractOrStatic()
    {
        var open = typeof(WidgetBase).Assembly.GetExportedTypes()
            .Where(type => type.IsClass && !type.IsSealed && !type.IsAbstract)
            .Select(type => type.FullName);

        Assert.Empty(open);
    }

    private static bool IsBaseClassLibrary(string name) =>
        name is "netstandard" or "mscorlib" || name == "System" || name.StartsWith("System.", StringComparison.Ordinal);

    private static bool IsExtensionsAbstraction(string name) =>
        name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal) && name.EndsWith(".Abstractions", StringComparison.Ordinal);
}
