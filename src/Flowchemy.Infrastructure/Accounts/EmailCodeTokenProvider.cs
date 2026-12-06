using Flowchemy.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;

namespace Flowchemy.Infrastructure.Accounts;

/// <summary>
/// The ASP.NET Core Identity token provider for password resets, email changes and email confirmation (DEC-037):
/// 6-digit codes from <see cref="AccountCodeStore"/> instead of Identity's time-based ones, which exist without being
/// sent, last a varying time and can't be used up. The host registers it under <see cref="ProviderName"/>.
/// </summary>
/// <param name="codes">The code store.</param>
public sealed class EmailCodeTokenProvider(AccountCodeStore codes) : IUserTwoFactorTokenProvider<FlowchemyUser>
{
    /// <summary>The name the host registers the provider under.</summary>
    public const string ProviderName = "FlowchemyEmailCode";

    /// <inheritdoc />
    public async Task<string> GenerateAsync(string purpose, UserManager<FlowchemyUser> manager, FlowchemyUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);
        return await codes.IssueAsync(user.Id, purpose, await manager.GetSecurityStampAsync(user).ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<FlowchemyUser> manager, FlowchemyUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);
        return await codes.VerifyAsync(user.Id, purpose, token, await manager.GetSecurityStampAsync(user).ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>Never: these codes confirm changes, not sign-ins (two-factor sign-in is on the ROADMAP).</remarks>
    public Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<FlowchemyUser> manager, FlowchemyUser user) => Task.FromResult(false);
}
