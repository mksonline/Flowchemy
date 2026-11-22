using Microsoft.AspNetCore.DataProtection;

namespace Flowchemy.Infrastructure.Credentials;

/// <summary>
/// Encrypts credential secrets with ASP.NET Core Data Protection (DEC-014). Only the vault reads a secret back, and only
/// the server ever sees one: secrets are never returned to the browser, logged or exported.
/// </summary>
public sealed class CredentialVault
{
    /// <summary>The Data Protection purpose; changing it would make every stored secret unreadable.</summary>
    public const string Purpose = "Flowchemy.Credentials.v1";

    private readonly IDataProtector _protector;

    /// <summary>Creates the vault.</summary>
    /// <param name="provider">The host's Data Protection provider, whose key ring lives in the data directory.</param>
    public CredentialVault(IDataProtectionProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _protector = provider.CreateProtector(Purpose);
    }

    /// <summary>Encrypts a secret for storage.</summary>
    /// <param name="secret">The plain secret.</param>
    /// <returns>The protected payload.</returns>
    public string Protect(string secret) => _protector.Protect(secret);

    /// <summary>Decrypts a stored secret.</summary>
    /// <param name="protectedSecret">The protected payload.</param>
    /// <returns>The plain secret.</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">The payload was tampered with, or its key is gone.</exception>
    public string Unprotect(string protectedSecret) => _protector.Unprotect(protectedSecret);
}
