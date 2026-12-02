using System.Text.RegularExpressions;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Department;

/// <param name="Undated">
/// Items ticked `[x]` with no date. GT-022 makes this zero in CI; it is surfaced anyway so a
/// locally edited checklist shows the problem before a push does.
/// </param>
public sealed record ProgressCounts(int Done, int Partial, int Todo, int Total, int Undated);

public sealed record ChecklistItem(string State, string Text, string? Date);

public sealed record DepartmentState(
    ProgressCounts Counts,
    IReadOnlyList<ChecklistItem> Unfinished,
    int GoldenTasks,
    string? Error);

public static partial class Progress
{
    // "- [x] Thing — 2026-12-02", "- [~] Partly done", "- [ ] Not yet".
    [GeneratedRegex(@"^\s*-\s*\[([ x~])\]\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"\b(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex Date();

    // "**31 tasks as of 2026-12-02.**"
    [GeneratedRegex(@"\*\*(\d+)\s+tasks\s+as\s+of", RegexOptions.IgnoreCase)]
    private static partial Regex TaskCount();

    public static DepartmentState Read(RepoFiles files)
    {
        var lines = files.ReadLines("docs/department/PROGRESS.md");
        if (lines.Count == 0)
        {
            return new DepartmentState(new ProgressCounts(0, 0, 0, 0, 0), [], 0,
                "docs/department/PROGRESS.md could not be read");
        }

        int done = 0, partial = 0, todo = 0, undated = 0;
        var unfinished = new List<ChecklistItem>();

        foreach (var raw in lines)
        {
            if (ItemLine().Match(raw.TrimEnd('\r')) is not { Success: true } m) continue;

            var mark = m.Groups[1].Value.ToLowerInvariant();
            var text = m.Groups[2].Value;
            var date = Date().Match(text) is { Success: true } d ? d.Groups[1].Value : null;

            switch (mark)
            {
                case "x":
                    done++;
                    if (date is null) undated++;
                    break;
                case "~":
                    partial++;
                    unfinished.Add(new ChecklistItem("partial", text, date));
                    break;
                default:
                    todo++;
                    unfinished.Add(new ChecklistItem("todo", text, date));
                    break;
            }
        }

        var counts = new ProgressCounts(done, partial, todo, done + partial + todo, undated);
        return new DepartmentState(counts, unfinished, GoldenTaskCount(files), null);
    }

    private static int GoldenTaskCount(RepoFiles files)
    {
        var text = files.ReadText("docs/department/golden-tasks.md");
        if (text is null) return 0;
        // The stated count, not a count of headings: the file's own header is what the department
        // reports, and a mismatch between them is a defect worth seeing rather than hiding.
        return TaskCount().Match(text) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
    }
}
