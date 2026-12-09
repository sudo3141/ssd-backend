using CodeRoom.Infrastructure.Admin;

namespace CodeRoom.Api.Admin.Pages;

public sealed class IndexModel(AdminService admin) : AdminPageModel
{
    public AdminCounts Counts { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => Counts = await admin.CountsAsync(ct);
}
