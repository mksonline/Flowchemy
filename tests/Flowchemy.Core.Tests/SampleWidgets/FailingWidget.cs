using Flowchemy.Core.Widgets;

namespace Flowchemy.Core.Tests.SampleWidgets;

/// <summary>Fails with an unexpected exception.</summary>
[Widget("test.failing", "Failing", "Testing")]
public sealed class FailingWidget : WidgetBase
{
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Boom: internal detail.");
}
