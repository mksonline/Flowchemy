using System.ComponentModel.DataAnnotations;
using Flowchemy.Infrastructure.Audit;
using Flowchemy.Infrastructure.Data;
using Flowchemy.Web.Hosting;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;

namespace Flowchemy.Web.Components.Account.Pages;

/// <summary>The sign-in page: a static form, rate-limited, with lockout after 5 wrong passwords and an audit trail.</summary>
public sealed partial class Login
{
    [CascadingParameter]
    private HttpContext HttpContext { get; set; } = default!;

    [Inject]
    private SignInManager<FlowchemyUser> SignInManager { get; set; } = default!;

    [Inject]
    private AuditLog Audit { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [SupplyParameterFromForm]
    private LoginInput Input { get; set; } = default!;

    [SupplyParameterFromQuery]
    private string? ReturnUrl { get; set; }

    private string? Error { get; set; }

    /// <inheritdoc />
    protected override void OnInitialized() => Input ??= new();

    private async Task SignInAsync()
    {
        var result = await SignInManager.PasswordSignInAsync(Input.Email, Input.Password, isPersistent: false, lockoutOnFailure: true);
        var user = await SignInManager.UserManager.FindByNameAsync(Input.Email);
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var type = result.Succeeded ? AuditEventTypes.SignInSucceeded : result.IsLockedOut ? AuditEventTypes.LockedOut : AuditEventTypes.SignInFailed;
        await Audit.WriteAsync(new AuditEntry(type, user?.Id, user?.WorkspaceId, Input.Email, ipAddress), HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            // Only paths on this site, so the sign-in page can't be used to send people elsewhere.
            Navigation.NavigateTo(LocalUrl.OrRoot(ReturnUrl), forceLoad: true);
        }
        else if (result.IsLockedOut)
        {
            Navigation.NavigateTo(AccountPages.LockoutPath, forceLoad: true);
        }
        else
        {
            Error = "Wrong email or password.";
        }
    }

    /// <summary>What the sign-in form posts.</summary>
    internal sealed class LoginInput
    {
        /// <summary>The account email.</summary>
        [Required(ErrorMessage = "Enter your email.")]
        [StringLength(AccountPages.MaxEmailLength, ErrorMessage = "The email is too long.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        public string Email { get; set; } = string.Empty;

        /// <summary>The password.</summary>
        [Required(ErrorMessage = "Enter your password.")]
        [StringLength(AccountPages.MaxPasswordLength, ErrorMessage = "The password is too long.")]
        public string Password { get; set; } = string.Empty;
    }
}
