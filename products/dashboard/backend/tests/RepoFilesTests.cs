using Dashboard.Infrastructure;

using Xunit;

namespace Dashboard.Tests;

public sealed class RepoFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dash-" + Guid.NewGuid().ToString("N"));

    public RepoFilesTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "docs", "specs"));
        File.WriteAllText(Path.Combine(_root, "docs", "specs", "001-a.md"), "# Spec 001: A");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Resolves_a_path_inside_the_root()
    {
        var files = new RepoFiles(_root);
        Assert.NotNull(files.Resolve("docs/specs/001-a.md"));
        Assert.Equal("# Spec 001: A", files.ReadText("docs/specs/001-a.md"));
    }

    // The dashboard builds paths from data: a spec's filename, a product directory name. One
    // traversal here would turn a read-only view of a repository into a read of the whole disk.
    [Theory]
    [InlineData("../../../etc/passwd")]
    [InlineData("docs/../../outside.txt")]
    [InlineData("docs/specs/../../../secrets")]
    public void Refuses_a_path_that_escapes_the_root(string relative) =>
        Assert.Null(new RepoFiles(_root).Resolve(relative));

    [Theory]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    [InlineData("   ")]
    public void Refuses_an_absolute_or_empty_path(string relative) =>
        Assert.Null(new RepoFiles(_root).Resolve(relative));

    // A Windows drive path is rooted on Windows and an ordinary (if odd) filename on Linux, so
    // asserting null here passed locally and failed CI on #110. What must hold on both platforms
    // is the guarantee itself: whatever comes back never leaves the root.
    [Theory]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData(@"\\server\share\x.txt")]
    public void Never_escapes_the_root_for_a_windows_style_path(string relative)
    {
        var resolved = new RepoFiles(_root).Resolve(relative);
        if (resolved is not null)
        {
            Assert.StartsWith(Path.GetFullPath(_root), resolved, StringComparison.OrdinalIgnoreCase);
        }
    }

    // A sibling directory whose name starts with the root's name passes a naive prefix check.
    [Fact]
    public void Refuses_a_sibling_directory_with_a_matching_prefix()
    {
        var sibling = _root + "_backup";
        Directory.CreateDirectory(sibling);
        try
        {
            Assert.Null(new RepoFiles(_root).Resolve($"../{Path.GetFileName(sibling)}/x.txt"));
        }
        finally
        {
            Directory.Delete(sibling, recursive: true);
        }
    }

    [Fact]
    public void Missing_files_read_as_empty_rather_than_throwing()
    {
        var files = new RepoFiles(_root);
        Assert.Null(files.ReadText("docs/nope.md"));
        Assert.Empty(files.ReadLines("docs/nope.md"));
        Assert.Empty(files.ListFiles("nope", "*.md"));
        Assert.Empty(files.ListDirectories("nope"));
    }

    [Fact]
    public void Discover_finds_the_root_from_a_nested_directory()
    {
        Directory.CreateDirectory(Path.Combine(_root, "products", "songs", "backend"));
        var found = RepoFiles.Discover(Path.Combine(_root, "products", "songs", "backend"));
        Assert.Equal(Path.GetFullPath(_root), Path.GetFullPath(found!));
    }

    [Fact]
    public void Discover_returns_null_outside_a_checkout()
    {
        var bare = Path.Combine(Path.GetTempPath(), "bare-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bare);
        try
        {
            // Temp is not inside a checkout. If this ever fails because a parent of the temp
            // directory happens to hold products/ and docs/specs/, the test is wrong, not the code.
            Assert.Null(RepoFiles.Discover(bare));
        }
        finally
        {
            Directory.Delete(bare, recursive: true);
        }
    }
}
