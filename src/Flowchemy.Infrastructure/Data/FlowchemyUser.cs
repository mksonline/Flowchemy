using Microsoft.AspNetCore.Identity;

namespace Flowchemy.Infrastructure.Data;

/// <summary>A Flowchemy account: an ASP.NET Core Identity user with its workspace (one per user in Iteration 1).</summary>
public sealed class FlowchemyUser : IdentityUser
{
    /// <summary>The longest preferences document the database keeps.</summary>
    public const int MaxPreferencesLength = 2048;

    /// <summary>The user's workspace.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>
    /// The user's preferences, such as the theme, as a small JSON document, or <see langword="null"/> for the defaults.
    /// The web app owns its shape and checks it; the database only keeps the text (DEC-028).
    /// </summary>
    public string? Preferences { get; set; }
}
