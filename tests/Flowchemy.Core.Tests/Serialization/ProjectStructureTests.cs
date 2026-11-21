using System.Text.Json.Nodes;
using Flowchemy.Core.Serialization;
using Flowchemy.Core.Validation;

namespace Flowchemy.Core.Tests.Serialization;

/// <summary>Each case breaks one rule of a minimal valid project and expects one issue code at one path.</summary>
public sealed class ProjectStructureTests
{
    private const string Minimal = """
        {
          "format": "flowchemy.project",
          "formatVersion": 1,
          "name": "Minimal",
          "workflows": [
            {
              "id": "main",
              "name": "Main",
              "widgets": [
                { "id": "a", "type": "test.source", "version": 1, "position": { "x": 0, "y": 0 } },
                { "id": "b", "type": "test.sink", "version": 1, "position": { "x": 1, "y": 1 } }
              ],
              "links": [ { "from": "a.out", "to": "b.in" } ]
            }
          ]
        }
        """;

    private static readonly Dictionary<string, (Action<JsonObject> Break, string Code, string Path)> Errors = new()
    {
        ["format missing"] = (p => p.Remove("format"), IssueCodes.NotAFlowchemyFile, "format"),
        ["format of another tool"] = (p => p["format"] = "flowise", IssueCodes.NotAFlowchemyFile, "format"),
        ["format not text"] = (p => p["format"] = 1, IssueCodes.NotAFlowchemyFile, "format"),
        ["format version newer"] = (p => p["formatVersion"] = 2, IssueCodes.UnsupportedFormatVersion, "formatVersion"),
        ["format version missing"] = (p => p.Remove("formatVersion"), IssueCodes.RequiredFieldMissing, "formatVersion"),
        ["format version zero"] = (p => p["formatVersion"] = 0, IssueCodes.InvalidFieldValue, "formatVersion"),
        ["format version fractional"] = (p => p["formatVersion"] = 1.5, IssueCodes.InvalidFieldValue, "formatVersion"),
        ["format version text"] = (p => p["formatVersion"] = "1", IssueCodes.InvalidFieldValue, "formatVersion"),
        ["name missing"] = (p => p.Remove("name"), IssueCodes.RequiredFieldMissing, "name"),
        ["name empty"] = (p => p["name"] = "", IssueCodes.RequiredFieldMissing, "name"),
        ["name not text"] = (p => p["name"] = 5, IssueCodes.InvalidFieldValue, "name"),
        ["name too long"] = (p => p["name"] = new string('x', 101), IssueCodes.InvalidFieldValue, "name"),
        ["description not text"] = (p => p["description"] = 5, IssueCodes.InvalidFieldValue, "description"),
        ["schema not text"] = (p => p["$schema"] = 5, IssueCodes.InvalidFieldValue, "$schema"),
        ["workflows missing"] = (p => p.Remove("workflows"), IssueCodes.RequiredFieldMissing, "workflows"),
        ["workflows empty"] = (p => p["workflows"] = new JsonArray(), IssueCodes.RequiredFieldMissing, "workflows"),
        ["workflows not array"] = (p => p["workflows"] = "main", IssueCodes.InvalidFieldValue, "workflows"),
        ["workflow not object"] = (p => p["workflows"]!.AsArray()[0] = 5, IssueCodes.InvalidFieldValue, "workflows[0]"),
        ["workflow id missing"] = (p => Workflow(p).Remove("id"), IssueCodes.RequiredFieldMissing, "workflows[0].id"),
        ["workflow id invalid"] = (p => Workflow(p)["id"] = "Main Flow", IssueCodes.InvalidId, "workflows[0].id"),
        ["workflow id twice"] = (p => p["workflows"]!.AsArray().Add(Workflow(p).DeepClone()), IssueCodes.DuplicateId, "workflows[1].id"),
        ["workflow name missing"] = (p => Workflow(p).Remove("name"), IssueCodes.RequiredFieldMissing, "workflows[0].name"),
        ["widgets missing"] = (p => Workflow(p).Remove("widgets"), IssueCodes.RequiredFieldMissing, "workflows[0].widgets"),
        ["links not array"] = (p => Workflow(p)["links"] = new JsonObject(), IssueCodes.InvalidFieldValue, "workflows[0].links"),
        ["widget not object"] = (p => Workflow(p)["widgets"]!.AsArray()[0] = "a", IssueCodes.InvalidFieldValue, "workflows[0].widgets[0]"),
        ["widget id twice"] = (p => Widget(p, 1)["id"] = "a", IssueCodes.DuplicateId, "workflows[0].widgets[1].id"),
        ["widget type missing"] = (p => Widget(p, 0).Remove("type"), IssueCodes.RequiredFieldMissing, "workflows[0].widgets[0].type"),
        ["widget version zero"] = (p => Widget(p, 0)["version"] = 0, IssueCodes.InvalidFieldValue, "workflows[0].widgets[0].version"),
        ["widget label not text"] = (p => Widget(p, 0)["label"] = 5, IssueCodes.InvalidFieldValue, "workflows[0].widgets[0].label"),
        ["widget position missing"] = (p => Widget(p, 0).Remove("position"), IssueCodes.RequiredFieldMissing, "workflows[0].widgets[0].position"),
        ["widget position not object"] = (p => Widget(p, 0)["position"] = "here", IssueCodes.InvalidFieldValue, "workflows[0].widgets[0].position"),
        ["widget position x not number"] = (p => Widget(p, 0)["position"]!["x"] = "left", IssueCodes.InvalidFieldValue, "workflows[0].widgets[0].position.x"),
        ["widget properties not object"] = (p => Widget(p, 0)["properties"] = new JsonArray(), IssueCodes.InvalidFieldValue, "workflows[0].widgets[0].properties"),
        ["link not object"] = (p => Workflow(p)["links"]!.AsArray()[0] = "a.out", IssueCodes.InvalidFieldValue, "workflows[0].links[0]"),
        ["link from missing"] = (p => FirstLink(p).Remove("from"), IssueCodes.RequiredFieldMissing, "workflows[0].links[0].from"),
        ["link to not text"] = (p => FirstLink(p)["to"] = 5, IssueCodes.InvalidFieldValue, "workflows[0].links[0].to"),
        ["link without dot"] = (p => FirstLink(p)["from"] = "a-out", IssueCodes.InvalidLink, "workflows[0].links[0].from"),
        ["link to capitalized port"] = (p => FirstLink(p)["to"] = "b.In", IssueCodes.InvalidLink, "workflows[0].links[0].to"),
        ["link to unknown widget"] = (p => FirstLink(p)["to"] = "zz.in", IssueCodes.LinkToUnknownWidget, "workflows[0].links[0].to"),
        ["viewport not object"] = (p => Workflow(p)["viewport"] = "x", IssueCodes.InvalidFieldValue, "workflows[0].viewport"),
        ["viewport zoom missing"] = (p => Workflow(p)["viewport"] = new JsonObject { ["x"] = 0, ["y"] = 0 }, IssueCodes.RequiredFieldMissing, "workflows[0].viewport.zoom"),
    };

    private static readonly Dictionary<string, (Action<JsonObject> Extend, string Path)> UnknownFields = new()
    {
        ["project"] = (p => p["colour"] = "blue", "colour"),
        ["workflow"] = (p => Workflow(p)["notes"] = "x", "workflows[0].notes"),
        ["widget"] = (p => Widget(p, 0)["colour"] = "blue", "workflows[0].widgets[0].colour"),
        ["position"] = (p => Widget(p, 0)["position"]!["z"] = 1, "workflows[0].widgets[0].position.z"),
        ["link"] = (p => FirstLink(p)["kind"] = "data", "workflows[0].links[0].kind"),
        ["viewport"] = (p => Workflow(p)["viewport"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["zoom"] = 1, ["angle"] = 0 }, "workflows[0].viewport.angle"),
    };

    public static TheoryData<string> ErrorCases => new(Errors.Keys);

    public static TheoryData<string> UnknownFieldCases => new(UnknownFields.Keys);

    [Fact]
    public void Read_MinimalProjectWithOptionalFields_Succeeds()
    {
        var project = Parse();
        project["description"] = "All optional fields set";
        project["exportedAt"] = "2026-11-20T09:30:00Z";
        project["exportedBy"] = "Flowchemy tests";
        Widget(project, 0)["label"] = "Source";
        Widget(project, 0)["properties"] = new JsonObject { ["anything"] = new JsonArray(1, "two") };
        Workflow(project)["viewport"] = new JsonObject { ["x"] = -10.5, ["y"] = 20, ["zoom"] = 0.75 };

        var result = ProjectSerializer.Read(project.ToJsonString());

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(issue => issue.Message)));
        Assert.Empty(result.Issues);
    }

    [Theory]
    [MemberData(nameof(ErrorCases))]
    public void Read_BrokenStructure_ReportsErrorAtPath(string caseName)
    {
        var (breakIt, code, path) = Errors[caseName];
        var project = Parse();
        breakIt(project);

        var result = ProjectSerializer.Read(project.ToJsonString());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Issues, issue => issue.Code == code && issue.Path == path && issue.Severity == IssueSeverity.Error);
    }

    [Theory]
    [MemberData(nameof(UnknownFieldCases))]
    public void Read_UnknownField_WarnsAndStillSucceeds(string caseName)
    {
        var (extend, path) = UnknownFields[caseName];
        var project = Parse();
        extend(project);

        var result = ProjectSerializer.Read(project.ToJsonString());

        Assert.True(result.Succeeded);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(IssueCodes.UnknownField, issue.Code);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(path, issue.Path);
    }

    private static JsonObject Parse() => JsonNode.Parse(Minimal)!.AsObject();

    private static JsonObject Workflow(JsonObject project) => project["workflows"]![0]!.AsObject();

    private static JsonObject Widget(JsonObject project, int index) => Workflow(project)["widgets"]![index]!.AsObject();

    private static JsonObject FirstLink(JsonObject project) => Workflow(project)["links"]![0]!.AsObject();
}
