namespace Flowchemy.Infrastructure.DocumentStores;

/// <summary>
/// Document store settings (configuration <c>Flowchemy:DocumentStores</c>, R1.40, owner decision Q20): the roots that
/// local and network stores may point into, the file size limit and the OneDrive app.
/// </summary>
public sealed class DocumentStoreOptions
{
    /// <summary>
    /// The folders stores may point into, each with a name the browser sees instead of its path. Empty means one root,
    /// <see cref="DocumentStoreRoots.DefaultName"/>, at <c>&lt;data&gt;/documents</c>.
    /// </summary>
    public List<DocumentStoreRootOptions> Roots { get; } = [];

    /// <summary>The largest file a store reads or adds, in bytes (20 MB by default).</summary>
    public long MaxFileBytes { get; set; } = 20 * 1024 * 1024;

    /// <summary>The OneDrive app; OneDrive stores are offered only when it has a client id and a secret.</summary>
    public OneDriveOptions OneDrive { get; set; } = new();
}

/// <summary>A folder that local or network stores may point into.</summary>
public sealed class DocumentStoreRootOptions
{
    /// <summary>The name users see, such as "Team share"; unique whatever its case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The folder: absolute, or relative to the data directory.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Whether the folder is a network share the server has mounted (a UNC path or a mount).</summary>
    public bool Network { get; set; }
}

/// <summary>
/// The OneDrive app the owner registers in Microsoft Entra (Q20). Its redirect URI is
/// <c>https://&lt;host&gt;/oauth/onedrive</c>. Keep the secret out of committed files: use user-secrets or an
/// environment variable.
/// </summary>
public sealed class OneDriveOptions
{
    /// <summary>The app's client (application) id.</summary>
    public string? ClientId { get; set; }

    /// <summary>The app's client secret.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>The tenant: <c>common</c> (personal and work or school accounts), <c>consumers</c>, <c>organizations</c> or a tenant id.</summary>
    public string Tenant { get; set; } = "common";

    /// <summary>The redirect URI registered for the app, when it isn't this server's own <c>/oauth/onedrive</c>.</summary>
    public string? RedirectUri { get; set; }

    /// <summary>The Microsoft identity platform; tests point it at a fake.</summary>
    public Uri AuthorityHost { get; set; } = new("https://login.microsoftonline.com/");

    /// <summary>Microsoft Graph; tests point it at a fake.</summary>
    public Uri GraphBase { get; set; } = new("https://graph.microsoft.com/v1.0/");

    /// <summary>Whether the app is configured.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}
