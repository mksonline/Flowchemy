using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flowchemy.Core.Model;

namespace Flowchemy.Core.Validation;

/// <summary>
/// Checks the structure of a parsed project file (<c>docs/WORKFLOW_FORMAT.md</c> §3) before it is deserialized:
/// format and version, required fields, JSON types, id rules, duplicate ids and link syntax.
/// </summary>
internal static class ProjectStructureValidator
{
    private const int MaxNameLength = 100;

    private static readonly string[] ProjectFields =
        ["$schema", "format", "formatVersion", "name", "description", "exportedAt", "exportedBy", "workflows"];

    private static readonly string[] WorkflowFields = ["id", "name", "widgets", "links", "viewport"];
    private static readonly string[] WidgetFields = ["id", "type", "version", "label", "position", "properties"];
    private static readonly string[] LinkFields = ["from", "to"];
    private static readonly string[] PositionFields = ["x", "y"];
    private static readonly string[] ViewportFields = ["x", "y", "zoom"];

    /// <summary>Adds every structural issue in <paramref name="root"/> to <paramref name="issues"/>.</summary>
    /// <param name="root">The parsed file.</param>
    /// <param name="issues">Receives the issues found.</param>
    public static void Validate(JsonNode? root, List<ValidationIssue> issues)
    {
        if (root is not JsonObject project || !IsFlowchemyProject(project))
        {
            issues.Add(Error(
                IssueCodes.NotAFlowchemyFile,
                "format",
                $"This isn't a Flowchemy project: \"format\" is missing or isn't \"{ProjectDocument.FormatName}\".",
                $"Export the project from Flowchemy, or add \"format\": \"{ProjectDocument.FormatName}\"."));
            return;
        }

        var version = RequireInteger(project, "formatVersion", string.Empty, issues);
        if (version > ProjectDocument.CurrentFormatVersion)
        {
            issues.Add(Error(
                IssueCodes.UnsupportedFormatVersion,
                "formatVersion",
                $"This file uses format version {version}; this version of Flowchemy reads up to version {ProjectDocument.CurrentFormatVersion}.",
                "Update Flowchemy, then import the file again."));
            return;
        }

        ReportUnknownFields(project, ProjectFields, string.Empty, issues);
        RequireString(project, "name", string.Empty, issues, MaxNameLength);
        OptionalString(project, "$schema", string.Empty, issues);
        OptionalString(project, "description", string.Empty, issues);
        OptionalString(project, "exportedAt", string.Empty, issues);
        OptionalString(project, "exportedBy", string.Empty, issues);

        var workflows = RequireArray(project, "workflows", string.Empty, issues);
        if (workflows is null)
        {
            return;
        }

        if (workflows.Count == 0)
        {
            issues.Add(Error(
                IssueCodes.RequiredFieldMissing,
                "workflows",
                "The project has no workflows.",
                "Add one, e.g. { \"id\": \"main\", \"name\": \"Main\", \"widgets\": [], \"links\": [] }."));
            return;
        }

        var workflowIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < workflows.Count; i++)
        {
            ValidateWorkflow(workflows[i], $"workflows[{i}]", workflowIds, issues);
        }
    }

    private static bool IsFlowchemyProject(JsonObject project) =>
        project["format"] is JsonValue format
        && format.GetValueKind() == JsonValueKind.String
        && format.GetValue<string>() == ProjectDocument.FormatName;

    private static void ValidateWorkflow(JsonNode? node, string path, HashSet<string> workflowIds, List<ValidationIssue> issues)
    {
        if (node is not JsonObject workflow)
        {
            issues.Add(WrongType(path, "an object"));
            return;
        }

        ReportUnknownFields(workflow, WorkflowFields, path, issues);
        RequireId(workflow, path, workflowIds, issues);
        RequireString(workflow, "name", path, issues);

        var widgetIds = new HashSet<string>(StringComparer.Ordinal);
        var widgets = RequireArray(workflow, "widgets", path, issues);
        for (var i = 0; widgets is not null && i < widgets.Count; i++)
        {
            ValidateWidget(widgets[i], $"{path}.widgets[{i}]", widgetIds, issues);
        }

        var links = RequireArray(workflow, "links", path, issues);
        for (var i = 0; links is not null && i < links.Count; i++)
        {
            ValidateLink(links[i], $"{path}.links[{i}]", widgetIds, issues);
        }

        var viewport = OptionalObject(workflow, "viewport", path, issues);
        if (viewport is not null)
        {
            var viewportPath = Join(path, "viewport");
            ReportUnknownFields(viewport, ViewportFields, viewportPath, issues);
            RequireNumber(viewport, "x", viewportPath, issues);
            RequireNumber(viewport, "y", viewportPath, issues);
            RequireNumber(viewport, "zoom", viewportPath, issues);
        }
    }

    private static void ValidateWidget(JsonNode? node, string path, HashSet<string> widgetIds, List<ValidationIssue> issues)
    {
        if (node is not JsonObject widget)
        {
            issues.Add(WrongType(path, "an object"));
            return;
        }

        ReportUnknownFields(widget, WidgetFields, path, issues);
        RequireId(widget, path, widgetIds, issues);
        RequireString(widget, "type", path, issues);
        RequireInteger(widget, "version", path, issues);
        OptionalString(widget, "label", path, issues);
        OptionalObject(widget, "properties", path, issues);

        var position = RequireObject(widget, "position", path, issues);
        if (position is not null)
        {
            var positionPath = Join(path, "position");
            ReportUnknownFields(position, PositionFields, positionPath, issues);
            RequireNumber(position, "x", positionPath, issues);
            RequireNumber(position, "y", positionPath, issues);
        }
    }

    private static void ValidateLink(JsonNode? node, string path, HashSet<string> widgetIds, List<ValidationIssue> issues)
    {
        if (node is not JsonObject link)
        {
            issues.Add(WrongType(path, "an object"));
            return;
        }

        ReportUnknownFields(link, LinkFields, path, issues);
        foreach (var end in LinkFields)
        {
            var text = RequireString(link, end, path, issues);
            if (text is null)
            {
                continue;
            }

            var endPath = Join(path, end);
            if (!PortAddress.TryParse(text, out var address))
            {
                issues.Add(Error(
                    IssueCodes.InvalidLink,
                    endPath,
                    $"\"{text}\" isn't in widgetId.portId form.",
                    "Write it like \"llm.prompt\": the widget id, a dot, then the port id."));
            }
            else if (!widgetIds.Contains(address.WidgetId))
            {
                issues.Add(Error(
                    IssueCodes.LinkToUnknownWidget,
                    endPath,
                    $"\"{text}\" refers to widget \"{address.WidgetId}\", which isn't in this workflow.",
                    "Check the widget ids in this workflow."));
            }
        }
    }

    private static void RequireId(JsonObject parent, string parentPath, HashSet<string> seen, List<ValidationIssue> issues)
    {
        var id = RequireString(parent, "id", parentPath, issues);
        if (id is null)
        {
            return;
        }

        var path = Join(parentPath, "id");
        if (!Identifiers.IsValidId(id))
        {
            issues.Add(Error(
                IssueCodes.InvalidId,
                path,
                $"\"{id}\" isn't a valid id.",
                "Use 1 to 64 lowercase letters, digits and '-', for example \"llm-2\"."));
        }
        else if (!seen.Add(id))
        {
            issues.Add(Error(IssueCodes.DuplicateId, path, $"The id \"{id}\" is used more than once.", "Rename one of them."));
        }
    }

    private static string? RequireString(
        JsonObject parent, string name, string parentPath, List<ValidationIssue> issues, int maxLength = int.MaxValue)
    {
        var path = Join(parentPath, name);
        if (!TryGetRequired(parent, name, path, issues, out var node))
        {
            return null;
        }

        if (node.GetValueKind() != JsonValueKind.String)
        {
            issues.Add(WrongType(path, "a string"));
            return null;
        }

        var text = node.GetValue<string>();
        if (text.Length == 0)
        {
            issues.Add(Missing(path, name));
            return null;
        }

        if (text.Length > maxLength)
        {
            issues.Add(Error(IssueCodes.InvalidFieldValue, path, $"\"{name}\" is longer than {maxLength} characters.", "Shorten it."));
            return null;
        }

        return text;
    }

    private static int? RequireInteger(JsonObject parent, string name, string parentPath, List<ValidationIssue> issues)
    {
        var path = Join(parentPath, name);
        if (!TryGetRequired(parent, name, path, issues, out var node))
        {
            return null;
        }

        if (node.GetValueKind() != JsonValueKind.Number || !node.AsValue().TryGetValue<int>(out var value) || value < 1)
        {
            issues.Add(WrongType(path, "a whole number of at least 1"));
            return null;
        }

        return value;
    }

    private static void RequireNumber(JsonObject parent, string name, string parentPath, List<ValidationIssue> issues)
    {
        var path = Join(parentPath, name);
        if (TryGetRequired(parent, name, path, issues, out var node)
            && (node.GetValueKind() != JsonValueKind.Number || !node.AsValue().TryGetValue<double>(out _)))
        {
            issues.Add(WrongType(path, "a number"));
        }
    }

    private static JsonArray? RequireArray(JsonObject parent, string name, string parentPath, List<ValidationIssue> issues)
    {
        var path = Join(parentPath, name);
        if (!TryGetRequired(parent, name, path, issues, out var node))
        {
            return null;
        }

        if (node is JsonArray array)
        {
            return array;
        }

        issues.Add(WrongType(path, "an array"));
        return null;
    }

    private static JsonObject? RequireObject(JsonObject parent, string name, string parentPath, List<ValidationIssue> issues)
    {
        var path = Join(parentPath, name);
        return TryGetRequired(parent, name, path, issues, out var node) ? AsObject(node, path, issues) : null;
    }

    private static JsonObject? OptionalObject(JsonObject parent, string name, string parentPath, List<ValidationIssue> issues) =>
        parent[name] is { } node ? AsObject(node, Join(parentPath, name), issues) : null;

    private static void OptionalString(JsonObject parent, string name, string parentPath, List<ValidationIssue> issues)
    {
        if (parent[name] is { } node && node.GetValueKind() != JsonValueKind.String)
        {
            issues.Add(WrongType(Join(parentPath, name), "a string"));
        }
    }

    private static JsonObject? AsObject(JsonNode node, string path, List<ValidationIssue> issues)
    {
        if (node is JsonObject value)
        {
            return value;
        }

        issues.Add(WrongType(path, "an object"));
        return null;
    }

    private static bool TryGetRequired(
        JsonObject parent, string name, string path, List<ValidationIssue> issues, [NotNullWhen(true)] out JsonNode? node)
    {
        node = parent[name];
        if (node is not null)
        {
            return true;
        }

        issues.Add(Missing(path, name));
        return false;
    }

    private static void ReportUnknownFields(JsonObject value, string[] knownFields, string path, List<ValidationIssue> issues)
    {
        foreach (var (name, _) in value)
        {
            if (Array.IndexOf(knownFields, name) < 0)
            {
                var issue = ValidationIssue.Warning(
                    IssueCodes.UnknownField,
                    $"The field \"{name}\" isn't part of the format and is ignored.",
                    "Remove it, or check its spelling.");
                issues.Add(issue with { Path = Join(path, name) });
            }
        }
    }

    private static ValidationIssue Missing(string path, string name) =>
        Error(IssueCodes.RequiredFieldMissing, path, $"The required field \"{name}\" is missing or empty.", $"Add it, e.g. \"{name}\": …");

    private static ValidationIssue WrongType(string path, string expected) =>
        Error(IssueCodes.InvalidFieldValue, path, $"\"{path}\" must be {expected}.", "Fix the value, or export the project from Flowchemy again.");

    private static ValidationIssue Error(string code, string path, string message, string recommendation) =>
        ValidationIssue.Error(code, message, recommendation) with { Path = path };

    private static string Join(string parentPath, string name) => parentPath.Length == 0 ? name : $"{parentPath}.{name}";
}
