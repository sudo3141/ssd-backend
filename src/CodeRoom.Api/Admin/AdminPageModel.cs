using CodeRoom.Api.Auth;
using CodeRoom.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CodeRoom.Api.Admin;

/// <summary>Common helpers for CMS pages: the current admin's id, flash messages and domain-error handling.</summary>
public abstract class AdminPageModel : PageModel
{
    /// <summary>Shown once on the next page (survives the redirect after a POST).</summary>
    [TempData]
    public string? Flash { get; set; }

    /// <summary>Error shown at the top of the current page.</summary>
    public string? Error { get; set; }

    protected Guid AdminId => User.GetUserId();

    /// <summary>
    /// Runs a change. On success: flash <paramref name="success"/> and redirect via <paramref name="next"/>.
    /// On a validation / conflict error: show it on the current page (re-rendered by <paramref name="redisplay"/>).
    /// </summary>
    protected async Task<IActionResult> TryAsync(Func<Task> action, string success, Func<IActionResult> next,
        Func<Task<IActionResult>> redisplay)
    {
        try
        {
            await action();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
        catch (DomainValidationException ex)
        {
            foreach (var (field, errors) in ex.Errors)
                foreach (var error in errors)
                    ModelState.AddModelError(field, error);
            Error = string.Join(" ", ex.Errors.SelectMany(e => e.Value));
            return await redisplay();
        }
        catch (DomainException ex)
        {
            Error = ex.Message;
            return await redisplay();
        }

        Flash = success;
        return next();
    }
}
