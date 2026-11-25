namespace Flowchemy.Web.Client.Api;

/// <summary>The server API the pages use (<c>/api/v1</c>). Failures throw <see cref="ApiException"/>.</summary>
public interface IFlowchemyApi
{
    /// <summary>Lists a page of projects, most recently changed first.</summary>
    /// <param name="search">Only projects whose name contains this text, if given.</param>
    /// <param name="page">The page, counted from 1; past the end, the server serves the last page.</param>
    /// <param name="pageSize">Projects per page, 1 to 100.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page, with the total number of matching projects.</returns>
    Task<ProjectPageDto> GetProjectsAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Gets a project.</summary>
    /// <param name="id">The project id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The project.</returns>
    Task<ProjectDto> GetProjectAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Creates a project with an empty <c>main</c> workflow.</summary>
    /// <param name="input">Its name and description.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The new project.</returns>
    Task<ProjectDto> CreateProjectAsync(ProjectInputDto input, CancellationToken cancellationToken);

    /// <summary>Renames a project or changes its description.</summary>
    /// <param name="id">The project id.</param>
    /// <param name="input">The new name and description.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The changed project.</returns>
    Task<ProjectDto> UpdateProjectAsync(Guid id, ProjectInputDto input, CancellationToken cancellationToken);

    /// <summary>Deletes a project with its workflows and files.</summary>
    /// <param name="id">The project id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when it is gone.</returns>
    Task DeleteProjectAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists a project's files, newest first.</summary>
    /// <param name="projectId">The project id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The files.</returns>
    Task<IReadOnlyList<StoredFileDto>> GetFilesAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Uploads a file to a project.</summary>
    /// <param name="projectId">The project id.</param>
    /// <param name="fileName">The file name.</param>
    /// <param name="content">The content.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The stored file.</returns>
    Task<StoredFileDto> UploadFileAsync(Guid projectId, string fileName, Stream content, CancellationToken cancellationToken);

    /// <summary>Deletes a project's file.</summary>
    /// <param name="projectId">The project id.</param>
    /// <param name="fileId">The file id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when it is gone.</returns>
    Task DeleteFileAsync(Guid projectId, Guid fileId, CancellationToken cancellationToken);

    /// <summary>Lists the credential kinds and their form fields.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The kinds.</returns>
    Task<IReadOnlyList<CredentialKindDto>> GetCredentialKindsAsync(CancellationToken cancellationToken);

    /// <summary>Lists the credentials by name.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The credentials, without secrets.</returns>
    Task<IReadOnlyList<CredentialDto>> GetCredentialsAsync(CancellationToken cancellationToken);

    /// <summary>Creates a credential.</summary>
    /// <param name="input">What the user entered.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The saved credential.</returns>
    Task<CredentialDto> CreateCredentialAsync(CredentialInputDto input, CancellationToken cancellationToken);

    /// <summary>Changes a credential.</summary>
    /// <param name="id">The credential id.</param>
    /// <param name="input">What the user entered.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The saved credential.</returns>
    Task<CredentialDto> UpdateCredentialAsync(Guid id, CredentialInputDto input, CancellationToken cancellationToken);

    /// <summary>Deletes a credential.</summary>
    /// <param name="id">The credential id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when it is gone.</returns>
    Task DeleteCredentialAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Checks that a credential's server answers.</summary>
    /// <param name="id">The credential id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome.</returns>
    Task<CredentialTestDto> TestCredentialAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Gets the server's limits that the browser checks before sending something, such as uploads.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The limits.</returns>
    Task<LimitsDto> GetLimitsAsync(CancellationToken cancellationToken);

    /// <summary>Changes some of the signed-in user's preferences; the server keeps the others as stored.</summary>
    /// <param name="change">The values to change.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The preferences as stored after the change.</returns>
    Task<PreferencesDto> SavePreferencesAsync(PreferencesChangeDto change, CancellationToken cancellationToken);
}
