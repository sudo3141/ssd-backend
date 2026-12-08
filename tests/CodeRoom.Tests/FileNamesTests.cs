using CodeRoom.Domain.Rooms;

namespace CodeRoom.Tests;

public class FileNamesTests
{
    [Theory]
    [InlineData("main.py")]
    [InlineData("README")]
    [InlineData(".gitignore")]
    [InlineData("my file (1).txt")]
    [InlineData("ăîșț.md")]
    public void Accepts_normal_names(string name) => Assert.Null(FileNames.Validate(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" main.py")]
    [InlineData("main.py ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("src/main.py")]
    [InlineData("src\\main.py")]
    [InlineData("a:b")]
    [InlineData("what?")]
    [InlineData("tab\there")]
    public void Rejects_invalid_names(string? name) => Assert.NotNull(FileNames.Validate(name));

    [Fact]
    public void Rejects_names_longer_than_255_characters()
    {
        Assert.Null(FileNames.Validate(new string('a', 255)));
        Assert.NotNull(FileNames.Validate(new string('a', 256)));
    }

    [Fact]
    public void Splits_a_relative_path_into_segments() =>
        Assert.Equal(["app", "utils", "helpers.py"], FileNames.SplitPath("app/utils/helpers.py"));

    [Theory]
    [InlineData("")]
    [InlineData("app/../secret.txt")]
    [InlineData("app/./x.py")]
    public void Rejects_paths_with_invalid_segments(string path) => Assert.Null(FileNames.SplitPath(path));

    [Theory]
    [InlineData("main.py", "python")]
    [InlineData("App.TSX", "typescript")]
    [InlineData("Dockerfile", "dockerfile")]
    [InlineData("notes", "plaintext")]
    [InlineData("data.unknown", "plaintext")]
    public void Maps_file_names_to_monaco_languages(string fileName, string expected) =>
        Assert.Equal(expected, FileLanguages.MonacoIdFor(fileName));
}
