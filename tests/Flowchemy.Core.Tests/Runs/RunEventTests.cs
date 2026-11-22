using System.Text.Json;
using Flowchemy.Core.Runs;
using Flowchemy.Core.Validation;

namespace Flowchemy.Core.Tests.Runs;

/// <summary>Run events cross the wire to the browser (M5), so their JSON shape is part of the contract.</summary>
public sealed class RunEventTests
{
    public static TheoryData<RunEvent, string> Events => new()
    {
        { new RunStarted("run-1", "main"), """{"type":"runStarted","runId":"run-1","workflowId":"main"}""" },
        { new WidgetStarted("llm"), """{"type":"widgetStarted","widgetId":"llm"}""" },
        {
            new WidgetSucceeded("llm", [new OutputPreview("response", "text", "ECHO: Hi")], 12),
            """{"type":"widgetSucceeded","widgetId":"llm","outputs":[{"portId":"response","dataType":"text","text":"ECHO: Hi"}],"elapsedMilliseconds":12}"""
        },
        { new WidgetFailed("llm", "Nope.", null), """{"type":"widgetFailed","widgetId":"llm","message":"Nope.","recommendation":null}""" },
        {
            new ResultPublished("result", "Greeting", "text", "ECHO: Hi"),
            """{"type":"resultPublished","widgetId":"result","title":"Greeting","dataType":"text","value":"ECHO: Hi"}"""
        },
        {
            new RunCompleted(RunStatus.Cancelled, [ValidationIssue.Warning("FCH3006", "No value.").AtPath("widgets[1].properties.template")], 40),
            """{"type":"runCompleted","status":"cancelled","issues":[{"code":"FCH3006","severity":"warning","message":"No value.","recommendation":null,"path":"widgets[1].properties.template","line":null,"column":null}],"elapsedMilliseconds":40}"""
        },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public void Serialize_AsRunEvent_WritesTheTypeFirstAndCamelCase(RunEvent runEvent, string expected)
    {
        Assert.Equal(expected, JsonSerializer.Serialize(runEvent, JsonSerializerOptions.Web));
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void Deserialize_AsRunEvent_RestoresTheEventType(RunEvent runEvent, string json)
    {
        var restored = JsonSerializer.Deserialize<RunEvent>(json, JsonSerializerOptions.Web);

        Assert.IsType(runEvent.GetType(), restored);
        Assert.Equal(json, JsonSerializer.Serialize(restored, JsonSerializerOptions.Web));
    }
}
