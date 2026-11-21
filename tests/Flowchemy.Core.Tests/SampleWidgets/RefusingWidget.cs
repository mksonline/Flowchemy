using Flowchemy.Core.Widgets;

namespace Flowchemy.Core.Tests.SampleWidgets;

/// <summary>Fails the expected way, with a message and a recommendation.</summary>
[Widget("test.refusing", "Refusing", "Testing")]
public sealed class RefusingWidget : WidgetBase
{
    protected override Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken) =>
        throw new WidgetException("Nope.", "Try something else.");
}
