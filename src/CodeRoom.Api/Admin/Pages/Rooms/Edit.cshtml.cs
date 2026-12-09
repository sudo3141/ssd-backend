using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CodeRoom.Api.Admin.Pages.Rooms;

public sealed class EditModel(AdminService admin) : AdminPageModel
{
    [BindProperty] public string Name { get; set; } = "";
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public RoomVisibility Visibility { get; set; }
    [BindProperty] public int? LanguageId { get; set; }

    public Room Room { get; private set; } = null!;
    public List<SelectListItem> LanguageOptions { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct))
            return NotFound();
        Name = Room.Name;
        Description = Room.Description;
        Visibility = Room.Visibility;
        LanguageId = Room.LanguageId;
        return Page();
    }

    public Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct) => TryAsync(
        () => admin.UpdateRoomAsync(id, Name, Description, Visibility, LanguageId, ct),
        "Room saved.", () => RedirectToPage(new { id }), () => RedisplayAsync(id, ct));

    public Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken ct) => TryAsync(
        () => admin.DeleteRoomAsync(id, ct),
        "Room deleted.", () => RedirectToPage("Index"), () => RedisplayAsync(id, ct));

    private async Task<IActionResult> RedisplayAsync(Guid id, CancellationToken ct) =>
        await LoadAsync(id, ct) ? Page() : NotFound();

    private async Task<bool> LoadAsync(Guid id, CancellationToken ct)
    {
        try
        {
            Room = await admin.GetRoomAsync(id, ct);
        }
        catch (NotFoundException)
        {
            return false;
        }

        LanguageOptions = (await admin.ListLanguagesAsync(ct))
            .Select(l => new SelectListItem(l.Name, l.Id.ToString()))
            .ToList();
        return true;
    }
}
