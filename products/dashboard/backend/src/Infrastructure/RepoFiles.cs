namespace Dashboard.Infrastructure;

/// <summary>
/// Read-only access to the department repository's own files, confined to one root.
/// </summary>
/// <remarks>
/// Every path the dashboard reads is derived from a repository-relative string, and some of those
/// strings come from data (a spec's filename, a product directory name). <see cref="Resolve"/> is
/// the single place that turns one into an absolute path, so there is one place to get the escape
/// check right rather than one per call site.
/// </remarks>
public sealed class RepoFiles(string root)
{
    // Trailing separator so a sibling directory whose name merely starts with the root's name
    // ("...\AI_Department_backup") cannot pass the prefix test below.
    private readonly string _root =
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

    public string Root => Path.TrimEndingDirectorySeparator(_root);

    /// <summary>Absolute path for a repository-relative path, or null if it escapes the root.</summary>
    public string? Resolve(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) return null;
        var full = Path.GetFullPath(Path.Combine(_root, relative));
        return full.StartsWith(_root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    public bool Exists(string relative) =>
        Resolve(relative) is { } p && (File.Exists(p) || Directory.Exists(p));

    public string? ReadText(string relative) =>
        Resolve(relative) is { } p && File.Exists(p) ? File.ReadAllText(p) : null;

    public IReadOnlyList<string> ReadLines(string relative) =>
        Resolve(relative) is { } p && File.Exists(p) ? File.ReadAllLines(p) : [];

    /// <summary>Repository-relative paths of files directly in a directory, sorted by name.</summary>
    public IReadOnlyList<string> ListFiles(string relativeDir, string pattern)
    {
        if (Resolve(relativeDir) is not { } dir || !Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir, pattern)
            .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/'))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Names of the immediate subdirectories of a directory, sorted.</summary>
    public IReadOnlyList<string> ListDirectories(string relativeDir)
    {
        if (Resolve(relativeDir) is not { } dir || !Directory.Exists(dir)) return [];
        return Directory.EnumerateDirectories(dir)
            .Select(d => Path.GetFileName(d.TrimEnd(Path.DirectorySeparatorChar)))
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Walks up from the running application to the repository root, recognised by holding both
    /// <c>products</c> and <c>docs/specs</c>. Returns null when the dashboard is running outside
    /// a checkout, which the caller must surface rather than guess at.
    /// </summary>
    public static string? Discover(string startDirectory)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(startDirectory));
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "products"))
                && Directory.Exists(Path.Combine(dir.FullName, "docs", "specs")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }
}
