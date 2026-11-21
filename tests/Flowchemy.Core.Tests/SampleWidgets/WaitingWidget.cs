using Flowchemy.Core.Widgets;

namespace Flowchemy.Core.Tests.SampleWidgets;

/// <summary>Waits until the run is cancelled.</summary>
[Widget("test.waiting", "Waiting", "Testing")]
public sealed class WaitingWidget : WidgetBase
{
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken) =>
        Task.Delay(Timeout.Infinite, cancellationToken);
}
