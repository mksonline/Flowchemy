namespace Flowchemy.Infrastructure.Audit;

/// <summary>The audit event types (<c>docs/SECURITY.md</c>, rate limiting and audit).</summary>
public static class AuditEventTypes
{
    /// <summary>The first-run setup created the admin account.</summary>
    public const string SetupCompleted = "setup.completed";

    /// <summary>A user signed in.</summary>
    public const string SignInSucceeded = "sign-in.succeeded";

    /// <summary>A sign-in failed.</summary>
    public const string SignInFailed = "sign-in.failed";

    /// <summary>Too many failed sign-ins locked an account.</summary>
    public const string LockedOut = "sign-in.locked-out";

    /// <summary>A credential was created.</summary>
    public const string CredentialCreated = "credential.created";

    /// <summary>A credential was changed.</summary>
    public const string CredentialUpdated = "credential.updated";

    /// <summary>A credential was deleted.</summary>
    public const string CredentialDeleted = "credential.deleted";

    /// <summary>A project was deleted.</summary>
    public const string ProjectDeleted = "project.deleted";
}
