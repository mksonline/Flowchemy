using Flowchemy.Core.Widgets;

namespace Flowchemy.Engine.Tests.SampleWidgets;

/// <summary>Publishes a number, which has no registered data type.</summary>
[Widget("test.number", "Number", "Testing")]
public sealed class NumberWidget : WidgetBase
{
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        context.Publish(42);
        return Task.CompletedTask;
    }
}
