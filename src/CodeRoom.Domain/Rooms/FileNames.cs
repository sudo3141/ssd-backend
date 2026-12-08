namespace CodeRoom.Domain.Rooms;

/// <summary>Rules for file and folder names (one path segment, not a path).</summary>
public static class FileNames
{
    public const int MaxLength = 255;

    private static readonly char[] ForbiddenChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>Returns an error message, or null when <paramref name="name"/> is a valid name.</summary>
    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Name is required.";
        if (name != name.Trim())
            return "Name cannot start or end with spaces.";
        if (name.Length > MaxLength)
            return $"Name must be at most {MaxLength} characters.";
        if (name is "." or "..")
            return "Name cannot be '.' or '..'.";
        if (name.IndexOfAny(ForbiddenChars) >= 0)
            return "Name cannot contain / \\ : * ? \" < > |";
        if (name.Any(char.IsControl))
            return "Name cannot contain control characters.";
        return null;
    }

    /// <summary>
    /// Splits a "/"-separated relative path (as used in templates and later imports) into
    /// validated segments. Returns null if any segment is invalid.
    /// </summary>
    public static IReadOnlyList<string>? SplitPath(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => Validate(s) is not null))
            return null;
        return segments;
    }
}
