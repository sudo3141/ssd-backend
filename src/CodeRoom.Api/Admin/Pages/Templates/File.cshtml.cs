using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Admin.Pages.Templates;

public sealed class FileModel(AdminService admin) : AdminPageModel
{
    [BindProperty(SupportsGet = true)] public int TemplateId { get; set; }
    [BindProperty(SupportsGet = true)] public int? FileId { get; set; }

    [BindProperty] public string Path { get; set; } = "";
    [BindProperty] public string? FileContent { get; set; }

    public string TemplateName { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            TemplateName = (await admin.GetTemplateAsync(TemplateId, ct)).Name;
            if (FileId is { } fileId)
            {
                var file = await admin.GetTemplateFileAsync(TemplateId, fileId, ct);
                Path = file.Path;
                FileContent = file.Content;
            }
            return Page();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if ((FileContent?.Length ?? 0) > RoomFile.ContentMaxLength)
        {
            Error = "The file is too large.";
            return RedisplayAsync(ct);
        }

        return TryAsync(
            () => admin.SaveTemplateFileAsync(TemplateId, FileId, Path, FileContent, ct),
            "File saved.", () => RedirectToPage("Edit", new { id = TemplateId }), () => RedisplayAsync(ct));
    }

    private async Task<IActionResult> RedisplayAsync(CancellationToken ct)
    {
        try
        {
            TemplateName = (await admin.GetTemplateAsync(TemplateId, ct)).Name;
            return Page();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
    }
}
