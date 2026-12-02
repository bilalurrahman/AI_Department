using Dashboard.Features.Department;
using Dashboard.Infrastructure;

using Xunit;

namespace Dashboard.Tests;

public sealed class ProgressTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "prog-" + Guid.NewGuid().ToString("N"));

    public ProgressTests() => Directory.CreateDirectory(Path.Combine(_root, "docs", "department"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private DepartmentState Read(string progress, string? golden = null)
    {
        File.WriteAllText(Path.Combine(_root, "docs", "department", "PROGRESS.md"), progress);
        if (golden is not null)
        {
            File.WriteAllText(Path.Combine(_root, "docs", "department", "golden-tasks.md"), golden);
        }
        return Progress.Read(new RepoFiles(_root));
    }

    [Fact]
    public void Counts_done_partial_and_todo()
    {
        var state = Read("""
            # Progress

            - [x] First thing — 2026-11-28
            - [x] Second thing — 2026-12-02
            - [~] Half done — 2026-12-02
            - [ ] Not started
            Some prose that is not a checklist item.
            """);

        Assert.Equal(2, state.Counts.Done);
        Assert.Equal(1, state.Counts.Partial);
        Assert.Equal(1, state.Counts.Todo);
        Assert.Equal(4, state.Counts.Total);
    }

    // GT-022 keeps this at zero in CI. Surfaced anyway so a locally edited checklist shows the
    // problem before a push does.
    [Fact]
    public void Flags_a_ticked_item_with_no_date()
    {
        var state = Read("- [x] Dated — 2026-12-02\n- [x] Undated with no date at all\n");
        Assert.Equal(2, state.Counts.Done);
        Assert.Equal(1, state.Counts.Undated);
    }

    // The unfinished items are the point of the view: five PROGRESS lines went stale in one build
    // because nothing showed what was still open.
    [Fact]
    public void Lists_only_the_unfinished_items()
    {
        var state = Read("""
            - [x] Done — 2026-12-02
            - [~] Golden tasks expanded — 2026-12-02
            - [ ] Bicep IaC
            """);

        Assert.Equal(2, state.Unfinished.Count);
        Assert.Equal("partial", state.Unfinished[0].State);
        Assert.Contains("Golden tasks", state.Unfinished[0].Text);
        Assert.Equal("todo", state.Unfinished[1].State);
        Assert.Null(state.Unfinished[1].Date);
    }

    [Fact]
    public void Reads_the_golden_task_count_the_file_states()
    {
        var state = Read("- [x] A — 2026-12-02",
            "# Golden tasks\n\n**31 tasks as of 2026-12-02.** GT-001…GT-012 came from the PLAYBOOK.");
        Assert.Equal(31, state.GoldenTasks);
    }

    [Fact]
    public void A_missing_golden_tasks_file_counts_zero_rather_than_throwing()
    {
        var state = Read("- [x] A — 2026-12-02");
        Assert.Equal(0, state.GoldenTasks);
        Assert.Null(state.Error);
    }

    // A dashboard pointed at a directory with no PROGRESS.md must say so, not report 0/0/0 as if
    // the department had no checklist.
    [Fact]
    public void A_missing_progress_file_is_an_explicit_error()
    {
        var state = Progress.Read(new RepoFiles(_root));
        Assert.NotNull(state.Error);
        Assert.Equal(0, state.Counts.Total);
    }

    [Fact]
    public void Tolerates_crlf_line_endings()
    {
        var state = Read("- [x] Done — 2026-12-02\r\n- [ ] Open\r\n");
        Assert.Equal(1, state.Counts.Done);
        Assert.Equal(1, state.Counts.Todo);
        Assert.Equal(0, state.Counts.Undated);
    }
}
