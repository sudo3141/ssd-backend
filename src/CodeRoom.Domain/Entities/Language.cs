namespace CodeRoom.Domain.Entities;

/// <summary>A programming language offered when creating a room (managed from the CMS).</summary>
public class Language
{
    public int Id { get; set; }

    /// <summary>Stable identifier used by the API, e.g. "python".</summary>
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Monaco editor language id, e.g. "python", "cpp".</summary>
    public string MonacoId { get; set; } = string.Empty;

    /// <summary>Extension of new files, including the dot, e.g. ".py".</summary>
    public string FileExtension { get; set; } = string.Empty;

    public ICollection<Template> Templates { get; set; } = [];
}
