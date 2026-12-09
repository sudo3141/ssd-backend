using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Admin.Pages.Users;

public sealed class IndexModel(AdminService admin) : AdminPageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    public IReadOnlyList<AdminUserRow> Users { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Users = await admin.ListUsersAsync(Q, ct);
}
