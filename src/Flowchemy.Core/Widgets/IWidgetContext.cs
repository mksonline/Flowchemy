using Microsoft.Extensions.Logging;

namespace Flowchemy.Core.Widgets;

/// <summary>What a running widget can see and do: read inputs, write outputs, publish results and use services.</summary>
public interface IWidgetContext
{
    /// <summary>Services for widgets, such as <c>IChatClientProvider</c> and <c>IFileStore</c>.</summary>
    IServiceProvider Services { get; }

    /// <summary>The logger for this widget run. Log ids and counts, never secrets, prompts or document contents.</summary>
    ILogger Logger { get; }

    /// <summary>Which run, workspace and widget instance this is.</summary>
    RunInfo Run { get; }

    /// <summary>Gets the first value linked to an input.</summary>
    /// <typeparam name="T">The port's value type.</typeparam>
    /// <param name="port">The input port.</param>
    /// <returns>The first linked value, or <see langword="default"/> when nothing is linked.</returns>
    T? Get<T>(Input<T> port);

    /// <summary>Gets every value linked to an input that allows several links.</summary>
    /// <typeparam name="T">The port's value type.</typeparam>
    /// <param name="port">The input port.</param>
    /// <returns>The linked values, in link order; empty when nothing is linked.</returns>
    IReadOnlyList<T> GetAll<T>(Input<T> port);

    /// <summary>Sets the value of an output for the widgets downstream.</summary>
    /// <typeparam name="T">The port's value type.</typeparam>
    /// <param name="port">The output port.</param>
    /// <param name="value">The value to send.</param>
    void Set<T>(Output<T> port, T value);

    /// <summary>Publishes a result to show in the run's output panel.</summary>
    /// <typeparam name="T">The result's type; its data type picks the output viewer.</typeparam>
    /// <param name="value">The result.</param>
    /// <param name="title">An optional title for the result.</param>
    void Publish<T>(T value, string? title = null);
}
