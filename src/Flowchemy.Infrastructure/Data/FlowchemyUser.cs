using Microsoft.AspNetCore.Identity;

namespace Flowchemy.Infrastructure.Data;

/// <summary>A Flowchemy account: an ASP.NET Core Identity user with its workspace (one per user in Iteration 1).</summary>
public sealed class FlowchemyUser : IdentityUser
{
    /// <summary>The user's workspace.</summary>
    public Guid WorkspaceId { get; set; }
}
