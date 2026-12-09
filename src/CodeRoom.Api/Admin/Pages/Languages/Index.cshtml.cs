using CodeRoom.Domain.Entities;
using CodeRoom.Infrastructure.Admin;

namespace CodeRoom.Api.Admin.Pages.Languages;

public sealed class IndexModel(AdminService admin) : AdminPageModel
{
    public IReadOnlyList<Language> Languages { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Languages = await admin.ListLanguagesAsync(ct);
}
