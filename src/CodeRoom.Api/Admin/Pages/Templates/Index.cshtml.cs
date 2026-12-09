using CodeRoom.Domain.Entities;
using CodeRoom.Infrastructure.Admin;

namespace CodeRoom.Api.Admin.Pages.Templates;

public sealed class IndexModel(AdminService admin) : AdminPageModel
{
    public IReadOnlyList<Template> Templates { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Templates = await admin.ListTemplatesAsync(ct);
}
