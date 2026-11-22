using System.Reflection;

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

        // The engine builds on Core alone: no widgets, ASP.NET Core, EF Core, UI or provider SDKs.
        ["Flowchemy.Engine"] = name => IsBaseClassLibrary(name) || name == "Flowchemy.Core" || IsExtensionsAbstraction(name),

        // Built-in widgets build on Core alone: never the engine, infrastructure, ASP.NET Core, EF Core or UI.
        ["Flowchemy.Widgets"] = name => IsBaseClassLibrary(name) || name == "Flowchemy.Core" || IsExtensionsAbstraction(name),

        // The test kit builds on Core (and Engine, once it needs it) and may use Microsoft.Extensions implementations.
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
    [InlineData("Flowchemy.Core", "Microsoft.AspNetCore.Http")]
    [InlineData("Flowchemy.Core", "Microsoft.EntityFrameworkCore")]
    [InlineData("Flowchemy.Core", "MudBlazor")]
    [InlineData("Flowchemy.Core", "OllamaSharp")]
    [InlineData("Flowchemy.Core", "Microsoft.Extensions.AI.OpenAI")]
    [InlineData("Flowchemy.Core", "Microsoft.Extensions.DependencyInjection")]
    [InlineData("Flowchemy.Engine", "Flowchemy.Widgets")]
    [InlineData("Flowchemy.Engine", "Microsoft.AspNetCore.Http")]
    [InlineData("Flowchemy.Engine", "Microsoft.EntityFrameworkCore")]
    [InlineData("Flowchemy.Engine", "MudBlazor")]
    [InlineData("Flowchemy.Engine", "OllamaSharp")]
    [InlineData("Flowchemy.Widgets", "Flowchemy.Engine")]
    [InlineData("Flowchemy.Widgets", "Flowchemy.Infrastructure")]
    [InlineData("Flowchemy.Widgets", "Microsoft.AspNetCore.Http")]
    [InlineData("Flowchemy.Widgets", "Microsoft.EntityFrameworkCore")]
    public void Rule_HigherLayerServerUiAndProviderAssemblies_AreRefused(string project, string assembly)
    {
        Assert.False(AllowedReferences[project](assembly));
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void PublicClasses_AreSealedAbstractOrStatic(string project)
    {
        var open = Assembly.Load(project).GetExportedTypes()
            .Where(type => type.IsClass && !type.IsSealed && !type.IsAbstract)
            .Select(type => type.FullName);

        Assert.Empty(open);
    }

    private static bool IsBaseClassLibrary(string name) =>
        name is "netstandard" or "mscorlib" || name == "System" || name.StartsWith("System.", StringComparison.Ordinal);

    private static bool IsExtensionsAbstraction(string name) =>
        name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal) && name.EndsWith(".Abstractions", StringComparison.Ordinal);
}
