using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Admin.Pages.Users;

public sealed class EditModel(AdminService admin, UserManager<User> users, TimeProvider time) : AdminPageModel
{
    [BindProperty] public string DisplayName { get; set; } = "";
    [BindProperty] public bool EmailConfirmed { get; set; }

    public User TargetUser { get; private set; } = null!;
    public bool IsAdmin { get; private set; }
    public bool IsLocked { get; private set; }
    public int OwnedRooms { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        if (!await LoadAsync(id))
            return NotFound();
        DisplayName = TargetUser.DisplayName;
        EmailConfirmed = TargetUser.EmailConfirmed;
        return Page();
    }

    public Task<IActionResult> OnPostAsync(Guid id) => TryAsync(
        () => admin.UpdateUserAsync(id, DisplayName, EmailConfirmed),
        "User saved.", () => RedirectToPage(new { id }), () => RedisplayAsync(id));

    public Task<IActionResult> OnPostAdminAsync(Guid id, bool makeAdmin) => TryAsync(
        () => admin.SetAdminAsync(id, makeAdmin, AdminId),
        makeAdmin ? "The user is now an administrator." : "Admin role removed.",
        () => RedirectToPage(new { id }), () => RedisplayAsync(id, keepForm: false));

    public Task<IActionResult> OnPostLockAsync(Guid id, bool locked) => TryAsync(
        () => admin.SetLockedAsync(id, locked, AdminId),
        locked ? "Account blocked." : "Account unblocked.",
        () => RedirectToPage(new { id }), () => RedisplayAsync(id, keepForm: false));

    public Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken ct) => TryAsync(
        () => admin.DeleteUserAsync(id, AdminId, ct),
        "Account deleted.", () => RedirectToPage("Index"), () => RedisplayAsync(id, keepForm: false));

    private async Task<IActionResult> RedisplayAsync(Guid id, bool keepForm = true)
    {
        if (!await LoadAsync(id))
            return NotFound();
        if (!keepForm)
        {
            DisplayName = TargetUser.DisplayName;
            EmailConfirmed = TargetUser.EmailConfirmed;
        }
        return Page();
    }

    private async Task<bool> LoadAsync(Guid id)
    {
        try
        {
            TargetUser = await admin.GetUserAsync(id);
        }
        catch (NotFoundException)
        {
            return false;
        }

        IsAdmin = await users.IsInRoleAsync(TargetUser, Roles.Admin);
        IsLocked = TargetUser.LockoutEnd is { } end && end > time.GetUtcNow();
        OwnedRooms = await admin.CountOwnedRoomsAsync(id);
        return true;
    }
}
