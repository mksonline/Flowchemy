using Flowchemy.Core.Descriptors;

namespace Flowchemy.Web.Client.Api;

/// <summary>
/// The calls the workflow editor makes: the widget catalog and a project's workflows. Failures throw
/// <see cref="ApiException"/>; a stale save has status 409.
/// </summary>
public interface IEditorApi
{
    /// <summary>Gets the descriptors of every widget the server offers.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The descriptors, in catalog order.</returns>
    Task<IReadOnlyList<WidgetDescriptor>> GetWidgetsAsync(CancellationToken cancellationToken);

    /// <summary>Loads a workflow of a project.</summary>
    /// <param name="projectId">The project id.</param>
    /// <param name="workflowId">The workflow id, such as <c>main</c>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workflow with its version.</returns>
    Task<WorkflowDto> GetWorkflowAsync(Guid projectId, string workflowId, CancellationToken cancellationToken);

    /// <summary>Saves a workflow of a project, if nobody saved it since <see cref="WorkflowSaveDto.Version"/>.</summary>
    /// <param name="projectId">The project id.</param>
    /// <param name="save">The version the editor has and the whole workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The new version.</returns>
    Task<WorkflowSavedDto> SaveWorkflowAsync(Guid projectId, WorkflowSaveDto save, CancellationToken cancellationToken);
}
