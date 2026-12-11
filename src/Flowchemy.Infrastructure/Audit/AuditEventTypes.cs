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

    /// <summary>A project was imported from a project file (R1.11, R1.32).</summary>
    public const string ProjectImported = "project.imported";

    /// <summary>A variable was deleted.</summary>
    public const string VariableDeleted = "variable.deleted";

    /// <summary>An API key was created; the subject is its name, never its value.</summary>
    public const string ApiKeyCreated = "api-key.created";

    /// <summary>An API key's description or value was replaced; the subject is its name, never its value.</summary>
    public const string ApiKeyUpdated = "api-key.updated";

    /// <summary>An API key was deleted.</summary>
    public const string ApiKeyDeleted = "api-key.deleted";

    /// <summary>A run was refused an API key: a host it isn't bound to, or a usage limit (R1.51). Never the value.</summary>
    public const string ApiKeyRefused = "api-key.refused";

    /// <summary>An assistant was created.</summary>
    public const string AssistantCreated = "assistant.created";

    /// <summary>An assistant was changed.</summary>
    public const string AssistantUpdated = "assistant.updated";

    /// <summary>An assistant was deleted.</summary>
    public const string AssistantDeleted = "assistant.deleted";

    /// <summary>A document store was created; the subject is its name.</summary>
    public const string DocumentStoreCreated = "document-store.created";

    /// <summary>A document store's settings changed; the subject is its name.</summary>
    public const string DocumentStoreUpdated = "document-store.updated";

    /// <summary>A OneDrive store was connected; the subject is its name, never a token.</summary>
    public const string DocumentStoreConnected = "document-store.connected";

    /// <summary>A document store was deleted.</summary>
    public const string DocumentStoreDeleted = "document-store.deleted";

    /// <summary>A 6-digit account code was sent; the subject is its purpose, never the code (DEC-037).</summary>
    public const string AccountCodeSent = "account.code-sent";

    /// <summary>Someone asked for a password reset code on the sign-in page; the subject is the matched user name.</summary>
    public const string PasswordResetRequested = "account.reset-requested";

    /// <summary>A password was reset with a code.</summary>
    public const string PasswordReset = "account.password-reset";

    /// <summary>A signed-in user changed their password with the current one.</summary>
    public const string PasswordChanged = "account.password-changed";

    /// <summary>A user changed their user name; the subject is the new name.</summary>
    public const string UserNameChanged = "account.username-changed";

    /// <summary>A user confirmed their email with a code.</summary>
    public const string EmailConfirmed = "account.email-confirmed";

    /// <summary>A user moved their account to another email.</summary>
    public const string EmailChanged = "account.email-changed";

    /// <summary>A user saved their profile; the values are personal data and stay out of the audit log (DEC-038).</summary>
    public const string ProfileUpdated = "account.profile-updated";
}
