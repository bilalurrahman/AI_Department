using Dashboard.Features.Pipeline;
using Dashboard.Infrastructure;
using Xunit;

namespace Dashboard.Tests;

public class ReleaseNotesTests
{
    private static GhPull Pull(
        int number, string title, bool merged = true, string? body = null,
        string[]? paths = null, string? mergeSha = null, int minutesAgo = 0) =>
        new(number, title, merged ? "MERGED" : "OPEN", body, $"https://example.test/pull/{number}",
            merged ? DateTimeOffset.UtcNow.AddMinutes(-minutesAgo) : null,
            DateTimeOffset.UtcNow.AddHours(-1),
            (paths ?? []).Select(p => new GhFile(p)).ToList(),
            mergeSha is null ? null : new GhCommit(mergeSha));

    private static GitHubSnapshot Snapshot(
        IEnumerable<GhPull>? pulls = null, IEnumerable<GhRun>? runs = null) =>
        new([], (pulls ?? []).ToList(), (runs ?? []).ToList(), null);

    [Theory]
    [InlineData("feat(dashboard): the journey view", ChangeKind.Feature, "dashboard", "the journey view")]
    [InlineData("fix(songs): one request when typing", ChangeKind.Fix, "songs", "one request when typing")]
    [InlineData("perf(api): fewer round trips", ChangeKind.Fix, "api", "fewer round trips")]
    [InlineData("chore: bump things", ChangeKind.Chore, null, "bump things")]
    [InlineData("docs(progress): record it [docs]", ChangeKind.Chore, "progress", "record it")]
    [InlineData("ci: start each stack", ChangeKind.Chore, null, "start each stack")]
    [InlineData("feat(songs)!: break the API", ChangeKind.Feature, "songs", "break the API")]
    public void Parses_a_conventional_title(
        string title, ChangeKind kind, string? scope, string subject)
    {
        var (parsed, parsedScope, parsedSubject) = ReleaseNotes.Parse(title);

        Assert.Equal(kind, parsed);
        Assert.Equal(scope, parsedScope);
        Assert.Equal(subject, parsedSubject);
    }

    // Guessing would put "WIP: something" under a confident heading with a confident subject.
    [Theory]
    [InlineData("WIP: something")]
    [InlineData("Merge branch 'main' into feat/x")]
    [InlineData("Bump the all group with 5 updates")]
    public void Leaves_an_unrecognised_title_unlabelled(string title)
    {
        var (kind, scope, subject) = ReleaseNotes.Parse(title);

        Assert.Equal(ChangeKind.Unlabelled, kind);
        Assert.Null(scope);
        Assert.Equal(title, subject);
    }

    [Fact]
    public void Groups_merged_pull_requests_and_ignores_open_ones()
    {
        var view = ReleaseNotes.Build(Snapshot([
            Pull(1, "feat(songs): add favourites", minutesAgo: 30),
            Pull(2, "fix(songs): stop double requests", minutesAgo: 20),
            Pull(3, "chore: bump deps", minutesAgo: 10),
            Pull(4, "feat(songs): not merged yet", merged: false),
            Pull(5, "Bump the all group", minutesAgo: 5),
        ]), product: null);

        Assert.Equal(4, view.Total);
        Assert.Single(view.Features);
        Assert.Single(view.Fixes);
        Assert.Single(view.Chores);
        Assert.Single(view.Unlabelled);
        Assert.DoesNotContain(4, view.Features.Select(e => e.Number));
    }

    [Fact]
    public void Orders_newest_first_within_a_group()
    {
        var view = ReleaseNotes.Build(Snapshot([
            Pull(1, "feat(a): older", minutesAgo: 90),
            Pull(2, "feat(a): newer", minutesAgo: 5),
        ]), product: null);

        Assert.Equal([2, 1], view.Features.Select(e => e.Number));
    }

    // The scope is a label somebody typed; the paths are what actually changed. A PR scoped
    // `(songs)` that only edits docs must not appear under the songs product.
    [Fact]
    public void Filters_by_the_paths_touched_not_the_scope()
    {
        var snapshot = Snapshot([
            Pull(1, "feat(songs): real work", paths: ["products/songs/backend/src/X.cs"]),
            Pull(2, "feat(songs): only docs", paths: ["docs/specs/007-x.md"]),
        ]);

        var songs = ReleaseNotes.Build(snapshot, product: "songs");

        Assert.Equal(1, songs.Total);
        Assert.Equal(1, songs.Features.Single().Number);
    }

    [Fact]
    public void Matches_the_product_regardless_of_casing()
    {
        var view = ReleaseNotes.Build(
            Snapshot([Pull(1, "feat(songs): x", paths: ["products/songs/backend/src/X.cs"])]),
            product: "Songs");

        Assert.Equal(1, view.Total);
    }

    [Fact]
    public void Carries_the_spec_number_and_every_product_touched()
    {
        var entry = ReleaseNotes.ToEntry(
            Pull(1, "feat(dashboard): slice 2", body: "Implements spec 008.",
                paths: ["products/dashboard/backend/src/X.cs", "products/songs/README.md"]),
            []);

        Assert.Equal(8, entry.SpecNumber);
        Assert.Equal(["dashboard", "songs"], entry.Products);
    }

    // The same suppression the journey view uses, through the same method, so the two cannot
    // disagree about which spec a pull request belongs to.
    [Fact]
    public void Ignores_a_spec_mentioned_only_inside_a_code_fence()
    {
        var entry = ReleaseNotes.ToEntry(
            Pull(1, "chore: tidy", body: "Before:\n\n```\nspec 005 said this\n```\n"), []);

        Assert.Null(entry.SpecNumber);
    }

    [Fact]
    public void Reports_a_missing_run_as_null_not_a_failure()
    {
        var entry = ReleaseNotes.ToEntry(Pull(1, "feat(a): x", mergeSha: "abc123"), []);

        Assert.Null(entry.RunResult);
    }

    [Fact]
    public void Says_there_is_no_release_boundary()
    {
        var view = ReleaseNotes.Build(Snapshot(), product: null);

        Assert.Contains("no git tag", view.Boundary);
        Assert.Equal(0, view.Total);
    }

    // An unreachable GitHub and a repository with nothing merged produce the same empty groups.
    [Fact]
    public void Keeps_the_unreachable_flag_so_empty_is_not_read_as_nothing()
    {
        var view = ReleaseNotes.Build(GitHubSnapshot.Unavailable("gh is not signed in"), null);

        Assert.False(view.GitHubAvailable);
        Assert.Equal("gh is not signed in", view.GitHubError);
        Assert.Equal(0, view.Total);
    }
}

public class RunsTests
{
    private static GhRun Run(
        string workflow, string? conclusion, string? status = "completed",
        int minutesAgo = 0, string? branch = "main", string? sha = "abc") =>
        new(workflow, conclusion, status, sha, "push", "https://example.test/run",
            DateTimeOffset.UtcNow.AddMinutes(-minutesAgo), branch, "a title");

    [Fact]
    public void Groups_runs_by_workflow_newest_first()
    {
        var workflows = Runs.Workflows([
            Run("CI", "success", minutesAgo: 30),
            Run("CI", "failure", minutesAgo: 5),
            Run("Evals (golden tasks)", "success", minutesAgo: 20),
        ]);

        Assert.Equal(["CI", "Evals (golden tasks)"], workflows.Select(w => w.Name));
        Assert.Equal("failure", workflows[0].Latest.Result);
        Assert.Equal(1, workflows[0].Passed);
        Assert.Equal(1, workflows[0].Failed);
    }

    // `gh` returns "" for a run still going. Treating that as a conclusion would render a running
    // job as an unknown result, which reads like a problem.
    [Fact]
    public void An_in_progress_run_has_no_result_and_is_counted_as_running()
    {
        var workflows = Runs.Workflows([Run("CI", "", status: "in_progress")]);

        Assert.Null(workflows[0].Latest.Result);
        Assert.True(workflows[0].Latest.Running);
        Assert.Equal(1, workflows[0].Running);
        Assert.Equal(0, workflows[0].Passed);
        Assert.Equal(0, workflows[0].Failed);
    }

    [Fact]
    public void Finds_the_eval_gate_by_name()
    {
        var workflows = Runs.Workflows([
            Run("CI", "success", minutesAgo: 1),
            Run("Evals (golden tasks)", "failure", minutesAgo: 10),
        ]);

        Assert.Equal("failure", Runs.EvalGate(workflows)!.Result);
    }

    // A rename only loses the call-out; the workflow still appears in the list.
    [Fact]
    public void Reports_no_eval_gate_rather_than_guessing_one()
    {
        var workflows = Runs.Workflows([Run("CI", "success")]);

        Assert.Null(Runs.EvalGate(workflows));
        Assert.Single(workflows);
    }

    [Fact]
    public void Names_a_workflow_with_no_name_rather_than_dropping_it()
    {
        var workflows = Runs.Workflows([Run(null!, "success")]);

        Assert.Equal("(unnamed workflow)", workflows[0].Name);
    }
}
