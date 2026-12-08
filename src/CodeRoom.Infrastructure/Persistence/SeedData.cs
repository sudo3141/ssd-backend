using CodeRoom.Domain.Entities;

namespace CodeRoom.Infrastructure.Persistence;

/// <summary>
/// Reference data inserted by the migrations (EF Core HasData): the supported languages and one
/// starter template each, plus a multi-file example. Administrators manage them later from the CMS.
/// Ids are fixed so migrations stay stable; never reuse an id.
/// </summary>
internal static class SeedData
{
    public static readonly Language[] Languages =
    [
        new() { Id = 1, Key = "python", Name = "Python", MonacoId = "python", FileExtension = ".py" },
        new() { Id = 2, Key = "javascript", Name = "JavaScript", MonacoId = "javascript", FileExtension = ".js" },
        new() { Id = 3, Key = "c", Name = "C", MonacoId = "c", FileExtension = ".c" },
        new() { Id = 4, Key = "cpp", Name = "C++", MonacoId = "cpp", FileExtension = ".cpp" },
        new() { Id = 5, Key = "java", Name = "Java", MonacoId = "java", FileExtension = ".java" },
        new() { Id = 6, Key = "csharp", Name = "C#", MonacoId = "csharp", FileExtension = ".cs" },
    ];

    public static readonly Template[] Templates =
    [
        new() { Id = 1, LanguageId = 1, Name = "Hello, World!", Description = "A single Python script." },
        new() { Id = 2, LanguageId = 2, Name = "Hello, World!", Description = "A single JavaScript (Node.js) script." },
        new() { Id = 3, LanguageId = 3, Name = "Hello, World!", Description = "A single C program." },
        new() { Id = 4, LanguageId = 4, Name = "Hello, World!", Description = "A single C++ program." },
        new() { Id = 5, LanguageId = 5, Name = "Hello, World!", Description = "A single Java class." },
        new() { Id = 6, LanguageId = 6, Name = "Hello, World!", Description = "A single C# program." },
        new() { Id = 7, LanguageId = 1, Name = "Python project", Description = "An entry point, a package with a helper module, and a README." },
    ];

    public static readonly TemplateFile[] TemplateFiles =
    [
        new() { Id = 1, TemplateId = 1, Path = "main.py", Content = "print(\"Hello, World!\")\n" },
        new() { Id = 2, TemplateId = 2, Path = "index.js", Content = "console.log(\"Hello, World!\");\n" },
        new()
        {
            Id = 3, TemplateId = 3, Path = "main.c",
            Content = "#include <stdio.h>\n\nint main(void) {\n    printf(\"Hello, World!\\n\");\n    return 0;\n}\n",
        },
        new()
        {
            Id = 4, TemplateId = 4, Path = "main.cpp",
            Content = "#include <iostream>\n\nint main() {\n    std::cout << \"Hello, World!\" << std::endl;\n    return 0;\n}\n",
        },
        new()
        {
            Id = 5, TemplateId = 5, Path = "Main.java",
            Content = "public class Main {\n    public static void main(String[] args) {\n        System.out.println(\"Hello, World!\");\n    }\n}\n",
        },
        new() { Id = 6, TemplateId = 6, Path = "Program.cs", Content = "Console.WriteLine(\"Hello, World!\");\n" },
        new()
        {
            Id = 7, TemplateId = 7, Path = "main.py",
            Content = "from app.greetings import greet\n\n\nif __name__ == \"__main__\":\n    print(greet(\"CodeRoom\"))\n",
        },
        new() { Id = 8, TemplateId = 7, Path = "app/__init__.py", Content = "" },
        new()
        {
            Id = 9, TemplateId = 7, Path = "app/greetings.py",
            Content = "def greet(name: str) -> str:\n    return f\"Hello, {name}!\"\n",
        },
        new()
        {
            Id = 10, TemplateId = 7, Path = "README.md",
            Content = "# Python project\n\nRun it with `python main.py`.\n",
        },
    ];
}
