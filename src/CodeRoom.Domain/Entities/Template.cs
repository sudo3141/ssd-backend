namespace CodeRoom.Domain.Entities;

/// <summary>Starter content for a new room: a set of files (and the folders in their paths).</summary>
public class Template
{
    public int Id { get; set; }

    public int LanguageId { get; set; }
    public Language Language { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public ICollection<TemplateFile> Files { get; set; } = [];
}

public class TemplateFile
{
    public int Id { get; set; }

    public int TemplateId { get; set; }
    public Template Template { get; set; } = null!;

    /// <summary>Path inside the room, with "/" separators, e.g. "src/main.py".</summary>
    public string Path { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;
}
