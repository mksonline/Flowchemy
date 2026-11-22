using Flowchemy.Core.Data;
using Flowchemy.Core.Tests.SampleWidgets;
using Flowchemy.Core.Widgets;
using Flowchemy.TestKit;
using Flowchemy.TestKit.SampleWidgets;
using Microsoft.Extensions.Logging;

namespace Flowchemy.Core.Tests.Widgets;

public sealed class WidgetBaseTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Constructor_Always_GivesPortsTheirIds()
    {
        var widget = new EverythingWidget();

        Assert.Equal("prompt", widget.Prompt.Id);
        Assert.Equal("context", widget.Context.Id);
        Assert.Equal("response", widget.Response.Id);
        Assert.Equal("response", widget.Response.ToString());
        Assert.Equal(typeof(IReadOnlyList<Document>), widget.Context.ValueType);
        Assert.Equal(typeof(string), widget.Response.ValueType);
    }

    [Fact]
    public async Task ExecuteAsync_WithValue_EmitsValueAndLogsTiming()
    {
        var harness = new WidgetTestHarness<TextSourceWidget>(w => w.Value = "Hello");

        await harness.ExecuteAsync(Token);

        Assert.Equal("Hello", harness.Output(w => w.Text));
        var finished = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Debug, finished.Level);
        Assert.Equal(1001, finished.EventId.Id);
    }

    [Fact]
    public async Task ExecuteAsync_InputsLinked_ReadsThem()
    {
        var harness = new WidgetTestHarness<EverythingWidget>(w => w.Title = "Answer")
            .WithInput(w => w.Prompt, "Hi")
            .WithInput(w => w.Context, [new Document("a.md", "A")])
            .WithInput(w => w.Context, [new Document("b.md", "B"), new Document("c.md", "C")]);

        await harness.ExecuteAsync(Token);

        Assert.Equal("Hi x3 (3 documents)", harness.Output(w => w.Response));
        Assert.Equal(new PublishedResult("Answer", "Title"), Assert.Single(harness.Published));
    }

    [Fact]
    public async Task ExecuteAsync_OptionalInputMissing_Runs()
    {
        var harness = new WidgetTestHarness<EverythingWidget>().WithInput(w => w.Prompt, "Hi");

        await harness.ExecuteAsync(Token);

        Assert.Equal("Hi x3 (0 documents)", harness.Output(w => w.Response));
    }

    [Fact]
    public async Task ExecuteAsync_RequiredInputMissing_ThrowsWithRecommendation()
    {
        var harness = new WidgetTestHarness<EverythingWidget>();

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("The input \"Prompt\" has no value.", exception.Message);
        Assert.Equal("Link an upstream widget to it.", exception.Recommendation);
    }

    [Fact]
    public async Task ExecuteAsync_RequiredPropertyEmpty_Throws()
    {
        var harness = new WidgetTestHarness<EverythingWidget>(w => w.Credential = default).WithInput(w => w.Prompt, "Hi");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("\"Connection\" is required.", exception.Message);
        Assert.NotNull(exception.Recommendation);
    }

    [Fact]
    public async Task ExecuteAsync_PropertyOutOfRange_Throws()
    {
        var harness = new WidgetTestHarness<EverythingWidget>(w => w.Count = 11).WithInput(w => w.Prompt, "Hi");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("\"Count\" must be a number from 1 to 10.", exception.Message);
    }

    [Fact]
    public async Task ExecuteAsync_ValidateReportsError_Throws()
    {
        var harness = new WidgetTestHarness<ValidatingWidget>(w => w.Template = "fail");

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("The template can't be \"fail\".", exception.Message);
    }

    [Fact]
    public async Task ExecuteAsync_ValidateReportsWarningOnly_Runs()
    {
        var harness = new WidgetTestHarness<ValidatingWidget>();

        await harness.ExecuteAsync(Token);

        Assert.Single(harness.Logger.Entries);
    }

    [Fact]
    public async Task ExecuteAsync_UnexpectedException_WrapsItAndLogsTheReference()
    {
        var harness = new WidgetTestHarness<FailingWidget>();

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.StartsWith("Failing failed unexpectedly (reference: ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("internal detail", exception.Message, StringComparison.Ordinal);
        Assert.NotNull(exception.Recommendation);
        Assert.IsType<InvalidOperationException>(exception.InnerException);

        var logged = Assert.Single(harness.Logger.Entries);
        Assert.Equal(LogLevel.Error, logged.Level);
        Assert.Equal(1002, logged.EventId.Id);
        Assert.Same(exception.InnerException, logged.Exception);
        var reference = exception.Message[^10..^2];
        Assert.Contains(reference, logged.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_ExpectedFailure_PassesThroughUnchanged()
    {
        var harness = new WidgetTestHarness<RefusingWidget>();

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.Equal("Nope.", exception.Message);
        Assert.Equal("Try something else.", exception.Recommendation);
        Assert.Empty(harness.Logger.Entries);
    }

    [Fact]
    public async Task ExecuteAsync_CancellationNobodyAskedFor_IsAnUnexpectedFailure()
    {
        var harness = new WidgetTestHarness<TimingOutWidget>();

        var exception = await Assert.ThrowsAsync<WidgetException>(() => harness.ExecuteAsync(Token));

        Assert.IsType<TaskCanceledException>(exception.InnerException);
    }

    [Fact]
    public async Task ExecuteAsync_CancelledWhileRunning_ThrowsOperationCanceled()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var harness = new WidgetTestHarness<WaitingWidget>();

        var run = harness.ExecuteAsync(cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Empty(harness.Logger.Entries);
    }

    [Fact]
    public async Task ExecuteAsync_AlreadyCancelled_ThrowsBeforeRunning()
    {
        var harness = new WidgetTestHarness<TextSourceWidget>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.ExecuteAsync(new CancellationToken(canceled: true)));

        Assert.Null(harness.Output(w => w.Text));
    }

    [Fact]
    public async Task ExecuteAsync_NullContext_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => new TextSourceWidget().ExecuteAsync(null!, Token));
    }

    [Fact]
    public void Validate_NotOverridden_FindsNothing()
    {
        Assert.Empty(new TextSourceWidget().Validate());
    }
}
