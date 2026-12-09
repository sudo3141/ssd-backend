using CodeRoom.Api.Auth;
using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace CodeRoom.Api.Admin.Pages;

[EnableRateLimiting(RateLimitPolicies.Auth)]
public sealed class LoginModel(UserManager<User> users, ILogger<LoginModel> logger) : AdminPageModel
{
    // Same message for unknown email, wrong password and non-admin accounts: don't reveal which one it was.
    private const string InvalidCredentials = "Invalid email or password, or this account is not an administrator.";

    [BindProperty] public string Email { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = string.IsNullOrWhiteSpace(Email) ? null : await users.FindByEmailAsync(Email.Trim());
        if (user is null)
            return Fail(InvalidCredentials);

        if (await users.IsLockedOutAsync(user))
            return Fail("Too many failed attempts or the account is blocked. Try again later.");

        if (!await users.CheckPasswordAsync(user, Password))
        {
            await users.AccessFailedAsync(user); // counts towards the lockout, like the API login
            return Fail(InvalidCredentials);
        }

        await users.ResetAccessFailedCountAsync(user);

        if (!await users.IsInRoleAsync(user, Roles.Admin))
        {
            logger.LogWarning("Non-admin user {UserId} tried to log in to the CMS", user.Id);
            return Fail(InvalidCredentials);
        }

        await HttpContext.SignInAsync(AdminArea.Scheme, AdminArea.CreatePrincipal(user));
        logger.LogInformation("Admin {UserId} logged in to the CMS", user.Id);

        // Only redirect back inside the admin area (no open redirect).
        return ReturnUrl is not null && Url.IsLocalUrl(ReturnUrl)
            && ReturnUrl.StartsWith(AdminArea.BasePath, StringComparison.OrdinalIgnoreCase)
            ? LocalRedirect(ReturnUrl)
            : RedirectToPage("/Index");
    }

    private PageResult Fail(string message)
    {
        Error = message;
        Password = "";
        return Page();
    }
}
