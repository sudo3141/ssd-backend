using System.ComponentModel.DataAnnotations;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Admin;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Admin.Pages.Languages;

public sealed class EditModel(AdminService admin) : AdminPageModel
{
    public sealed class LanguageInput
    {
        [Required, StringLength(32), RegularExpression("^[a-zA-Z0-9_+#.-]+$", ErrorMessage = "Use letters, digits and - _ + # . only.")]
        public string Key { get; set; } = "";

        [Required, StringLength(64)]
        public string Name { get; set; } = "";

        [Required, StringLength(32)]
        public string MonacoId { get; set; } = "";

        [Required, StringLength(16), RegularExpression(@"^\.?[a-zA-Z0-9_+-]+$", ErrorMessage = "For example .py or .cpp")]
        public string FileExtension { get; set; } = "";
    }

    [BindProperty(SupportsGet = true)] public int? Id { get; set; }
    [BindProperty] public LanguageInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (Id is null)
            return Page();
        try
        {
            var l = await admin.GetLanguageAsync(Id.Value, ct);
            Input = new LanguageInput { Key = l.Key, Name = l.Name, MonacoId = l.MonacoId, FileExtension = l.FileExtension };
            return Page();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Page();

        var id = Id;
        return await TryAsync(
            async () => id = await admin.SaveLanguageAsync(Id, Input.Key, Input.Name, Input.MonacoId, Input.FileExtension, ct),
            "Language saved.", () => RedirectToPage(new { id }), () => Task.FromResult<IActionResult>(Page()));
    }

    public Task<IActionResult> OnPostDeleteAsync(CancellationToken ct) => TryAsync(
        () => admin.DeleteLanguageAsync(Id ?? 0, ct),
        "Language deleted.", () => RedirectToPage("Index"), ReloadAsync);

    private async Task<IActionResult> ReloadAsync()
    {
        ModelState.Clear();
        var error = Error;
        var result = await OnGetAsync(HttpContext.RequestAborted);
        Error = error;
        return result;
    }
}
