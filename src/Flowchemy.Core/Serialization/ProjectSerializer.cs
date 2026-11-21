using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Flowchemy.Core.Model;
using Flowchemy.Core.Validation;

namespace Flowchemy.Core.Serialization;

/// <summary>
/// Reads and writes project files. It is the one serializer behind storage, export and import, so they can't drift
/// apart (<c>docs/ARCHITECTURE.md</c> §5, <c>docs/WORKFLOW_FORMAT.md</c>).
/// </summary>
public static class ProjectSerializer
{
    // Reader depth is set above the limit so a too-deep file is reported as FCH1004 rather than as a syntax error.
    private const int ScanMaxDepth = ProjectReadOptions.MaxDepth * 2;

    private static readonly JsonTypeInfo<ProjectDocument> WriteTypeInfo = CreateWriteTypeInfo();

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = ProjectReadOptions.MaxDepth,
    };

    /// <summary>
    /// Writes <paramref name="project"/> in the canonical form: one property per line, two-space indentation,
    /// <c>\n</c> line endings, a final newline, fields in format order and no <see langword="null"/> values. Reading
    /// the result and writing it again gives the same text.
    /// </summary>
    /// <param name="project">The project to write.</param>
    /// <returns>The project file's text.</returns>
    public static string Write(ProjectDocument project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return JsonSerializer.Serialize(project, WriteTypeInfo) + "\n";
    }

    /// <summary>
    /// Reads a project file. Comments and trailing commas are accepted; size and nesting are limited. Every problem is
    /// reported as a <see cref="ValidationIssue"/> rather than an exception.
    /// </summary>
    /// <param name="json">The file's text.</param>
    /// <param name="options">Limits to apply; <see cref="ProjectReadOptions.Default"/> when <see langword="null"/>.</param>
    /// <returns>The project when the file has no errors, and every issue found.</returns>
    public static ProjectReadResult Read(string json, ProjectReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        options ??= ProjectReadOptions.Default;
        var issues = new List<ValidationIssue>();

        var text = json.StartsWith('﻿') ? json[1..] : json;
        var size = Encoding.UTF8.GetByteCount(text);
        if (size > options.MaxBytes)
        {
            issues.Add(ValidationIssue.Error(
                IssueCodes.TooLargeOrTooDeep,
                $"The file is {size} bytes; the limit is {options.MaxBytes} bytes.",
                "Split the project, or remove unused workflows."));
            return new ProjectReadResult(null, issues);
        }

        var utf8 = Encoding.UTF8.GetBytes(text);
        if (!ScanSyntax(utf8, issues))
        {
            return new ProjectReadResult(null, issues);
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(utf8, documentOptions: DocumentOptions);
        }
        catch (JsonException ex)
        {
            // Duplicate property names are the only error left once the syntax scan has passed.
            issues.Add(InvalidJson(ex));
            return new ProjectReadResult(null, issues);
        }

        ProjectStructureValidator.Validate(root, issues);
        if (issues.Exists(issue => issue.Severity == IssueSeverity.Error))
        {
            return new ProjectReadResult(null, issues);
        }

        return new ProjectReadResult(root!.Deserialize(FlowchemyJsonContext.Default.ProjectDocument), issues);
    }

    private static bool ScanSyntax(ReadOnlySpan<byte> utf8, List<ValidationIssue> issues)
    {
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
            MaxDepth = ScanMaxDepth,
        });

        try
        {
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray
                    && reader.CurrentDepth >= ProjectReadOptions.MaxDepth)
                {
                    issues.Add(ValidationIssue.Error(
                        IssueCodes.TooLargeOrTooDeep,
                        $"The file is nested more than {ProjectReadOptions.MaxDepth} levels deep.",
                        "Remove deeply nested values, or split the project."));
                    return false;
                }
            }

            return true;
        }
        catch (JsonException ex)
        {
            issues.Add(InvalidJson(ex));
            return false;
        }
    }

    private static ValidationIssue InvalidJson(JsonException ex)
    {
        var detail = ex.Message;
        var positionText = detail.IndexOf(" LineNumber:", StringComparison.Ordinal);
        if (positionText >= 0)
        {
            detail = detail[..positionText];
        }

        return ValidationIssue.Error(
            IssueCodes.InvalidJson,
            $"The file isn't valid JSON. {detail.Trim()}",
            "Check for a missing comma, quote or bracket at this position.") with
        {
            Line = ex.LineNumber is { } line ? (int)line + 1 : null,
            Column = ex.BytePositionInLine is { } column ? (int)column + 1 : null,
        };
    }

    private static JsonTypeInfo<ProjectDocument> CreateWriteTypeInfo()
    {
        var options = new JsonSerializerOptions(FlowchemyJsonContext.Default.Options)
        {
            NewLine = "\n",

            // Exports are standalone files that people edit by hand (P8) and never embed in HTML, so only the
            // characters JSON itself requires are escaped.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        return (JsonTypeInfo<ProjectDocument>)options.GetTypeInfo(typeof(ProjectDocument));
    }
}
