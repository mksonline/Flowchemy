using System.Diagnostics;
using Flowchemy.Core.Validation;

namespace Flowchemy.Core.Widgets;

/// <summary>
/// The base class of every widget. Derive from it, declare ports and properties with attributes, and put the
/// behaviour in <see cref="ExecuteCoreAsync"/>. Required-input and property checks, the logging scope, timing,
/// cancellation and error wrapping happen here once, for every widget (<c>docs/WIDGET_GUIDE.md</c>).
/// </summary>
/// <remarks>
/// Overriders: keep a public parameterless constructor (the serializer and the catalog create widgets), get services
/// from <see cref="IWidgetContext.Services"/>, pass the cancellation token on, and throw <see cref="WidgetException"/>
/// for expected failures.
/// </remarks>
public abstract class WidgetBase
{
    /// <summary>Initializes the widget and gives every port its id.</summary>
    /// <exception cref="InvalidOperationException">The widget class breaks a widget rule; the message says which.</exception>
    protected WidgetBase() => WidgetMetadata.For(GetType()).BindPorts(this);

    /// <summary>
    /// Runs the widget: checks its properties and required inputs, then calls <see cref="ExecuteCoreAsync"/> inside a
    /// logging scope and logs how long it took.
    /// </summary>
    /// <param name="context">What the widget can see and do during this run.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A task that completes when the widget has finished.</returns>
    /// <exception cref="WidgetException">
    /// A check failed, the widget reported an expected failure, or it failed unexpectedly; unexpected failures get a
    /// generic message with a reference, and the details go to the log only.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task ExecuteAsync(IWidgetContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var metadata = WidgetMetadata.For(GetType());
        ThrowIfNotReady(metadata, context);

        using var scope = WidgetLog.BeginWidgetScope(context.Logger, metadata.Widget.Id, context.Run.WidgetId);
        var started = Stopwatch.GetTimestamp();
        try
        {
            await ExecuteCoreAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsUnexpected(exception, cancellationToken))
        {
            var reference = Guid.NewGuid().ToString("N")[..8];
            WidgetLog.FailedUnexpectedly(context.Logger, exception, metadata.Widget.Id, context.Run.WidgetId, reference);
            throw new WidgetException(
                $"{metadata.Widget.Name} failed unexpectedly (reference: {reference}).",
                "Try again. If it keeps failing, give this reference to whoever runs this Flowchemy server.",
                exception);
        }

        WidgetLog.Finished(context.Logger, metadata.Widget.Id, context.Run.WidgetId, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>Checks the widget's settings beyond what attributes express; the default finds nothing.</summary>
    /// <returns>Issues to report, for example a template placeholder without a value.</returns>
    public virtual IEnumerable<ValidationIssue> Validate() => [];

    /// <summary>Does the widget's work: read inputs, write outputs, publish results.</summary>
    /// <param name="context">What the widget can see and do during this run.</param>
    /// <param name="cancellationToken">Cancels the run; pass it to every asynchronous call.</param>
    /// <returns>A task that completes when the work is done.</returns>
    protected abstract Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken);

    private static bool IsUnexpected(Exception exception, CancellationToken cancellationToken) =>
        exception is not WidgetException && !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested);

    private void ThrowIfNotReady(WidgetMetadata metadata, IWidgetContext context)
    {
        var error = WidgetValidator.Validate(this).FirstOrDefault(issue => issue.Severity == IssueSeverity.Error);
        if (error is not null)
        {
            throw new WidgetException(error.Message, error.Recommendation);
        }

        var missing = metadata.Inputs.FirstOrDefault(input => input.Required && !input.HasValue(this, context));
        if (missing is not null)
        {
            throw new WidgetException($"The input \"{missing.Label}\" has no value.", "Link an upstream widget to it.");
        }
    }
}
