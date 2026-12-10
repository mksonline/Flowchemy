using Flowchemy.Web.Client.Api;

namespace Flowchemy.Web.Client.Editor;

/// <summary>
/// What the editor's components share, cascaded from the project page: the workflow, the workspace's resources the
/// pickers offer, the Designer or Expert view and the widget being dragged from the panel. <see cref="Revision"/> grows
/// whenever something other than a widget changes, so cards that render only on change know to render again.
/// </summary>
/// <param name="model">The workflow being edited.</param>
/// <param name="projectId">The project the workflow belongs to.</param>
public sealed class EditorSession(EditorModel model, Guid projectId)
{
    private EditorView _view;
    private string? _selected;

    /// <summary>Raised when the view, the resources or the selection change.</summary>
    public event Action? Changed;

    /// <summary>Gets the workflow being edited.</summary>
    public EditorModel Model { get; } = model;

    /// <summary>Gets the project id.</summary>
    public Guid ProjectId { get; } = projectId;

    /// <summary>Gets a number that grows with every change other than to a widget.</summary>
    public int Revision { get; private set; }

    /// <summary>Gets the workspace's credentials, by name, for credential fields.</summary>
    public IReadOnlyList<string> Credentials { get; private set; } = [];

    /// <summary>Gets the project's files, for file fields.</summary>
    public IReadOnlyList<StoredFileDto> Files { get; private set; } = [];

    /// <summary>Gets or sets the view: Designer hides advanced settings behind Auto chips (R1.50, Q25).</summary>
    public EditorView View
    {
        get => _view;
        set
        {
            if (_view != value)
            {
                _view = value;
                Raise();
            }
        }
    }

    /// <summary>Gets or sets the id of the selected widget, or <see langword="null"/>.</summary>
    public string? Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Raise();
            }
        }
    }

    /// <summary>Gets or sets the widget type being dragged from the panel, until it is dropped.</summary>
    public string? DraggedWidget { get; set; }

    /// <summary>Gets the names of the workspace's variables, API keys and stores (also in <see cref="EditorModel.Names"/>).</summary>
    public WorkspaceNames Names => Model.Names;

    /// <summary>Sets the workspace's resources once they are loaded.</summary>
    /// <param name="credentials">The credentials' names.</param>
    /// <param name="files">The project's files.</param>
    /// <param name="names">The variables', API keys' and stores' names.</param>
    public void SetResources(IReadOnlyList<string> credentials, IReadOnlyList<StoredFileDto> files, WorkspaceNames names)
    {
        Credentials = credentials;
        Files = files;
        Model.Names = names;
        Raise();
    }

    private void Raise()
    {
        Revision++;
        Changed?.Invoke();
    }
}
