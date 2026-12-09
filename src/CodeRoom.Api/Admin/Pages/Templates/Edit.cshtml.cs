using System.ComponentModel.DataAnnotations;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CodeRoom.Api.Admin.Pages.Templates;

public sealed class EditModel(AdminService admin) : AdminPageModel
{
    public sealed class TemplateInput
    {
        [Required, StringLength(80)]
        public string Name { get; set; } = "";

        [StringLength(500)]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Choose a language.")]
        public int? LanguageId { get; set; }
    }

    [BindProperty(SupportsGet = true)] public int? Id { get; set; }
    [BindProperty] public TemplateInput Input { get; set; } = new();

    public IReadOnlyList<TemplateFile> Files { get; private set; } = [];
    public List<SelectListItem> LanguageOptions { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await LoadAsync(fillForm: true, ct))
            return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await RedisplayAsync(ct);

        var id = Id;
        return await TryAsync(
            async () => id = await admin.SaveTemplateAsync(Id, Input.LanguageId!.Value, Input.Name, Input.Description, ct),
            "Template saved.", () => RedirectToPage(new { id }), () => RedisplayAsync(ct));
    }

    public Task<IActionResult> OnPostDeleteAsync(CancellationToken ct) => TryAsync(
        () => admin.DeleteTemplateAsync(Id ?? 0, ct),
        "Template deleted.", () => RedirectToPage("Index"), () => RedisplayAsync(ct, fillForm: true));

    public Task<IActionResult> OnPostDeleteFileAsync(int fileId, CancellationToken ct) => TryAsync(
        () => admin.DeleteTemplateFileAsync(Id ?? 0, fileId, ct),
        "File deleted.", () => RedirectToPage(new { id = Id }), () => RedisplayAsync(ct, fillForm: true));

    private async Task<IActionResult> RedisplayAsync(CancellationToken ct, bool fillForm = false)
    {
        if (fillForm)
            ModelState.Clear();
        return await LoadAsync(fillForm, ct) ? Page() : NotFound();
    }

    private async Task<bool> LoadAsync(bool fillForm, CancellationToken ct)
    {
        LanguageOptions = (await admin.ListLanguagesAsync(ct))
            .Select(l => new SelectListItem(l.Name, l.Id.ToString()))
            .ToList();

        if (Id is null)
            return true;

        try
        {
            var template = await admin.GetTemplateAsync(Id.Value, ct);
            Files = template.Files.ToList();
            if (fillForm)
                Input = new TemplateInput { Name = template.Name, Description = template.Description, LanguageId = template.LanguageId };
            return true;
        }
        catch (NotFoundException)
        {
            return false;
        }
    }
}
