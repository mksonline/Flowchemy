using System.Text.Json.Serialization;

namespace Flowchemy.Web.Client.Api;

/// <summary>How the Projects page shows projects; JSON says <c>tiles</c> or <c>list</c>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProjectView>))]
public enum ProjectView
{
    /// <summary>Coloured tiles with the widgets each project uses.</summary>
    [JsonStringEnumMemberName("tiles")]
    Tiles,

    /// <summary>A compact table, one row per project.</summary>
    [JsonStringEnumMemberName("list")]
    List,
}
