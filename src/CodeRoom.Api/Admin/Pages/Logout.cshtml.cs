using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Admin.Pages;

/// <summary>POST only (from the header button), so a link or image elsewhere cannot log the admin out.</summary>
public sealed class LogoutModel : AdminPageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        await HttpContext.SignOutAsync(AdminArea.Scheme);
        return RedirectToPage("/Login");
    }
}
