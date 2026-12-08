using CodeRoom.Domain.Rooms;

namespace CodeRoom.Tests;

public class FileTreeTests
{
    // root
    // ├── src
    // │   └── utils
    // │       └── deep
    // └── docs
    private static readonly Guid Root = Guid.NewGuid();
    private static readonly Guid Src = Guid.NewGuid();
    private static readonly Guid Utils = Guid.NewGuid();
    private static readonly Guid Deep = Guid.NewGuid();
    private static readonly Guid Docs = Guid.NewGuid();

    private static readonly FileTree Tree = new(
    [
        new FolderNode(Root, null, ""),
        new FolderNode(Src, Root, "src"),
        new FolderNode(Utils, Src, "utils"),
        new FolderNode(Deep, Utils, "deep"),
        new FolderNode(Docs, Root, "docs"),
    ]);

    [Fact]
    public void Computes_paths_from_the_root()
    {
        Assert.Equal("", Tree.PathOf(Root));
        Assert.Equal("src/utils/deep", Tree.PathOf(Deep));
        Assert.Equal("main.py", Tree.PathOf(Root, "main.py"));
        Assert.Equal("src/utils/helpers.py", Tree.PathOf(Utils, "helpers.py"));
    }

    [Fact]
    public void Computes_depth_and_subtree_height()
    {
        Assert.Equal(0, Tree.Depth(Root));
        Assert.Equal(3, Tree.Depth(Deep));
        Assert.Equal(2, Tree.SubtreeHeight(Src));
        Assert.Equal(0, Tree.SubtreeHeight(Docs));
    }

    [Fact]
    public void Detects_moving_a_folder_into_itself_or_a_descendant()
    {
        Assert.True(Tree.IsSameOrInside(Src, Src));
        Assert.True(Tree.IsSameOrInside(Deep, Src));
        Assert.False(Tree.IsSameOrInside(Docs, Src));
        Assert.False(Tree.IsSameOrInside(Src, Utils)); // moving utils into src's parent is fine
    }

    [Fact]
    public void Knows_which_folders_belong_to_the_room()
    {
        Assert.True(Tree.Contains(Utils));
        Assert.False(Tree.Contains(Guid.NewGuid()));
    }
}
