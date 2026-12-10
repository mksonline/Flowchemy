using System.Text.Json.Nodes;
using Flowchemy.Core.Catalog;
using Flowchemy.Core.Model;
using Flowchemy.Core.Validation;
using Flowchemy.Core.Widgets;
using Flowchemy.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Web.Api;

/// <summary>
/// The workspace resources a workflow names in its properties: credentials by name and uploaded files by id. Step 6
/// of the import pipeline (<c>docs/WORKFLOW_FORMAT.md</c> §4): a missing one is FCH5001 or FCH5002, a warning on import
/// and an error on a run.
/// </summary>
internal static class WorkflowReferences
{
    /// <summary>Finds the credentials and files a workflow names that the current workspace doesn't have.</summary>
    /// <param name="workflow">The workflow.</param>
    /// <param name="catalog">The widget catalog, to know which properties are credentials and files.</param>
    /// <param name="db">The workspace-scoped database.</param>
    /// <param name="severity">Warning on import, error on a run.</param>
    /// <param name="pathPrefix">Put before each path, such as <c>workflows[0].</c> on import.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>One issue per missing reference.</returns>
    public static async Task<List<ValidationIssue>> CheckAsync(
        WorkflowDocument workflow, IWidgetCatalog catalog, FlowchemyDbContext db, IssueSeverity severity, string pathPrefix, CancellationToken cancellationToken)
    {
        var credentials = Find(workflow, catalog, Editors.Credential)
            .Select(found => (found.Path, Name: Text(found.Value)))
            .Where(found => !string.IsNullOrWhiteSpace(found.Name))
            .ToList();
        var files = Find(workflow, catalog, Editors.File)
            .Select(found => (found.Path, Id: Text((found.Value as JsonObject)?["id"]), Name: Text((found.Value as JsonObject)?["name"])))
            .Where(found => !string.IsNullOrEmpty(found.Id))
            .ToList();

        var issues = new List<ValidationIssue>();
        if (credentials.Count > 0)
        {
            var names = credentials.Select(found => found.Name!).Distinct().ToList();
            var known = await db.Credentials.AsNoTracking().Where(row => names.Contains(row.Name)).Select(row => row.Name).ToListAsync(cancellationToken);
            issues.AddRange(credentials.Where(found => !known.Contains(found.Name!)).Select(found => new ValidationIssue(
                    IssueCodes.CredentialNotFound,
                    severity,
                    $"This workspace has no credential named \"{found.Name}\".",
                    "Create a credential with that name, or pick another one in the widget.")
                .AtPath(pathPrefix + found.Path)));
        }

        if (files.Count > 0)
        {
            var ids = files.Select(found => Guid.TryParse(found.Id, out var id) ? id : Guid.Empty).Distinct().ToList();
            var known = await db.Files.AsNoTracking().Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToListAsync(cancellationToken);
            issues.AddRange(files.Where(found => !Guid.TryParse(found.Id, out var id) || !known.Contains(id)).Select(found => new ValidationIssue(
                    IssueCodes.FileNotFound,
                    severity,
                    $"This workspace has no file \"{found.Name ?? found.Id}\".",
                    "Upload the file, then pick it in the Document Loader.")
                .AtPath(pathPrefix + found.Path)));
        }

        return issues;
    }

    /// <summary>Gives every file a workflow names its new id, for example in a duplicated project.</summary>
    /// <param name="workflow">The workflow.</param>
    /// <param name="catalog">The widget catalog, to know which properties are files.</param>
    /// <param name="newIds">The new id of each old id; ids not in it stay.</param>
    /// <returns>The workflow with its file references changed.</returns>
    public static WorkflowDocument ReplaceFiles(WorkflowDocument workflow, IWidgetCatalog catalog, IReadOnlyDictionary<string, string> newIds)
    {
        var fileProperties = workflow.Widgets
            .Select(node => catalog.TryGetDescriptor(node.Type, out var descriptor)
                ? descriptor.Properties.Where(property => property.Editor == Editors.File).Select(property => property.Id).ToHashSet(StringComparer.Ordinal)
                : [])
            .ToList();
        return workflow with
        {
            Widgets = [.. workflow.Widgets.Select((node, i) =>
            {
                if (node.Properties is null || fileProperties[i].Count == 0)
                {
                    return node;
                }

                var properties = (JsonObject)node.Properties.DeepClone();
                foreach (var id in fileProperties[i])
                {
                    if (properties[id] is JsonObject file && Text(file["id"]) is { } old && newIds.TryGetValue(old, out var replacement))
                    {
                        file["id"] = replacement;
                    }
                }

                return node with { Properties = properties };
            })],
        };
    }

    private static string? Text(JsonNode? node) =>
        node?.GetValueKind() == System.Text.Json.JsonValueKind.String ? node.GetValue<string>() : null;

    private static IEnumerable<(string Path, JsonNode Value)> Find(WorkflowDocument workflow, IWidgetCatalog catalog, string editor)
    {
        for (var i = 0; i < workflow.Widgets.Count; i++)
        {
            var node = workflow.Widgets[i];
            if (node.Properties is null || !catalog.TryGetDescriptor(node.Type, out var descriptor))
            {
                continue;
            }

            foreach (var property in descriptor.Properties.Where(property => property.Editor == editor))
            {
                if (node.Properties[property.Id] is { } value)
                {
                    yield return ($"widgets[{i}].properties.{property.Id}", value);
                }
            }
        }
    }
}
