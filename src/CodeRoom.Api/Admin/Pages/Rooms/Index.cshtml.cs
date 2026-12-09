using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Admin.Pages.Rooms;

public sealed class IndexModel(AdminService admin) : AdminPageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    public IReadOnlyList<AdminRoomRow> Rooms { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Rooms = await admin.ListRoomsAsync(Q, ct);
}
