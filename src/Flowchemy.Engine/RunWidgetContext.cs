using Flowchemy.Core.Data;
using Flowchemy.Core.Runs;
using Flowchemy.Core.Widgets;
using Microsoft.Extensions.Logging;

namespace Flowchemy.Engine;

/// <summary>
/// The <see cref="IWidgetContext"/> of one widget in a run. Inputs come from the outputs of upstream widgets, in link
/// order and converted when the ports' data types differ; a missing or <see langword="null"/> output counts as no value.
/// </summary>
/// <param name="widget">The widget being run.</param>
/// <param name="outputs">The output values of the run so far, by widget id and port id; the widget's outputs are added.</param>
/// <param name="dataTypes">The data types, to label published results.</param>
/// <param name="services">The services the widget can use.</param>
/// <param name="logger">The widget's logger.</param>
/// <param name="run">The run, workspace and widget ids.</param>
internal sealed class RunWidgetContext(
    AnalyzedWidget widget,
    Dictionary<(string WidgetId, string PortId), object> outputs,
    DataTypeRegistry dataTypes,
    IServiceProvider services,
    ILogger logger,
    RunInfo run) : IWidgetContext
{
    private readonly List<ResultPublished> _published = [];

    /// <inheritdoc />
    public IServiceProvider Services { get; } = services;

    /// <inheritdoc />
    public ILogger Logger { get; } = logger;

    /// <inheritdoc />
    public RunInfo Run { get; } = run;

    /// <summary>The results the widget published, in order.</summary>
    public IReadOnlyList<ResultPublished> Published => _published;

    /// <inheritdoc />
    public T? Get<T>(Input<T> port)
    {
        var values = GetAll(port);
        return values.Count > 0 ? values[0] : default;
    }

    /// <inheritdoc />
    public IReadOnlyList<T> GetAll<T>(Input<T> port)
    {
        ArgumentNullException.ThrowIfNull(port);
        var values = new List<T>();
        foreach (var link in widget.Incoming)
        {
            if (link.ToPort.Id == port.Id && outputs.TryGetValue((link.From.Id, link.FromPort.Id), out var value))
            {
                values.Add((T)(link.Converter is null ? value : link.Converter.Convert(value)));
            }
        }

        return values;
    }

    /// <inheritdoc />
    public void Set<T>(Output<T> port, T value)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (value is null)
        {
            outputs.Remove((widget.Id, port.Id));
        }
        else
        {
            outputs[(widget.Id, port.Id)] = value;
        }
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> has no registered data type.</exception>
    public void Publish<T>(T value, string? title = null)
    {
        var dataType = dataTypes.Find(typeof(T))
            ?? throw new InvalidOperationException($"A {typeof(T).Name} can't be published: it has no registered data type.");
        _published.Add(new ResultPublished(widget.Id, title, dataType.Id, value));
    }
}
