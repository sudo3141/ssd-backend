namespace CodeRoom.Domain.Rooms;

/// <summary>Maps a file name to the Monaco editor language used to highlight it.</summary>
public static class FileLanguages
{
    private static readonly Dictionary<string, string> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".py"] = "python",
        [".js"] = "javascript", [".mjs"] = "javascript", [".cjs"] = "javascript", [".jsx"] = "javascript",
        [".ts"] = "typescript", [".tsx"] = "typescript",
        [".c"] = "c", [".h"] = "c",
        [".cpp"] = "cpp", [".cc"] = "cpp", [".cxx"] = "cpp", [".hpp"] = "cpp",
        [".cs"] = "csharp",
        [".java"] = "java",
        [".go"] = "go",
        [".rs"] = "rust",
        [".php"] = "php",
        [".rb"] = "ruby",
        [".kt"] = "kotlin",
        [".swift"] = "swift",
        [".sql"] = "sql",
        [".html"] = "html", [".htm"] = "html",
        [".css"] = "css", [".scss"] = "scss",
        [".json"] = "json",
        [".xml"] = "xml",
        [".yml"] = "yaml", [".yaml"] = "yaml",
        [".md"] = "markdown",
        [".sh"] = "shell",
        [".txt"] = "plaintext",
    };

    public static string MonacoIdFor(string fileName)
    {
        if (fileName.Equals("Dockerfile", StringComparison.OrdinalIgnoreCase))
            return "dockerfile";
        return ByExtension.GetValueOrDefault(Path.GetExtension(fileName), "plaintext");
    }
}
