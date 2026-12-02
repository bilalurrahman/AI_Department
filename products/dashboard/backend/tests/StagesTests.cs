using Dashboard.Features.Journey;
using Dashboard.Features.Products;
using Dashboard.Infrastructure;

using Xunit;

namespace Dashboard.Tests;

public sealed class StagesTests
{
    private static Spec Spec(int number, string status = "Shipped", int? ticket = 24) =>
        new($"docs/specs/{number:000}-x.md", number, "A thing", status, "songs", true, ticket, null);

    private static GhPull Pull(
        int number, string title, string? body = null, bool merged = false, string? sha = null) =>
        new(number, title, merged ? "MERGED" : "OPEN", body, $"https://example.invalid/{number}",
            merged ? DateTimeOffset.UtcNow : null, DateTimeOffset.UtcNow, [],
            sha is null ? null : new GhCommit(sha));

    private static GhRun Run(string sha, string? conclusion, string? status = "completed") =>
        new("CI", conclusion, status, sha, "push", "https://example.invalid/run", DateTimeOffset.UtcNow);

    // ---- matching pull requests to an item -------------------------------------------------

    [Fact]
    public void Matches_a_pull_request_that_mentions_the_issue()
    {
        var pulls = Stages.PullsFor(24, null, [Pull(28, "feat: songs UI", "Closes #24.")]);
        Assert.Equal([28], pulls.Select(p => p.Number));
    }

    [Theory]
    [InlineData("Implements spec 006")]
    [InlineData("implements spec-006 at last")]
    [InlineData("see docs/specs/006-favourite-songs.md")]
    [InlineData("Slice 2 of specs/006")]
    public void Matches_a_pull_request_that_mentions_the_spec(string body)
    {
        var pulls = Stages.PullsFor(null, Spec(6), [Pull(29, "feat: persistence", body)]);
        Assert.Equal([29], pulls.Select(p => p.Number));
    }

    // "#240" must not match issue 24.
    [Fact]
    public void Does_not_match_a_longer_number_that_merely_starts_the_same()
    {
        Assert.Empty(Stages.PullsFor(24, null, [Pull(28, "t", "see #240 and #2400")]));
    }

    // PR bodies in this repo routinely cite earlier PRs ("#100 added the restore test"). If an
    // issue happened to share that number the link would be invented out of nothing.
    [Fact]
    public void Never_matches_a_pull_request_against_its_own_number()
    {
        Assert.Empty(Stages.PullsFor(106, null, [Pull(106, "feat: thing", "builds on #100")]));
    }

    // Found by running slice 1 against this repository: PR #109 quoted other specs' prose inside a
    // code fence to show what the old links looked like, and that attached it to issues #21 and
    // #24. A wrong link is worse than a missing one, because it makes a stage's claim false.
    [Fact]
    public void Ignores_a_mention_inside_a_fenced_code_block()
    {
        var body = "Shows what the old prose looked like:\n\n```\n005: see issue #21\n006: issue #24\n```\n\nNothing here is about them.";
        Assert.Empty(Stages.PullsFor(24, null, [Pull(109, "feat(evals): ticket field", body)]));
        Assert.Empty(Stages.PullsFor(21, null, [Pull(109, "feat(evals): ticket field", body)]));
    }

    [Fact]
    public void Ignores_a_mention_inside_a_blockquote()
    {
        var body = "> Approved on 2026-11-29. The request in issue #24 was for an app you can use.\n\nThis PR is about something else.";
        Assert.Empty(Stages.PullsFor(24, null, [Pull(110, "chore: unrelated", body)]));
    }

    [Fact]
    public void Still_matches_a_mention_in_ordinary_prose_after_a_quoted_block()
    {
        var body = "```\nquoted #99\n```\n\nCloses #24 for real.";
        Assert.Equal([28], Stages.PullsFor(24, null, [Pull(28, "feat: thing", body)]).Select(p => p.Number));
    }

    // An unterminated fence must not swallow the rest of the body silently — but it is quoted
    // material either way, so dropping to the end is the safe direction.
    [Fact]
    public void An_unterminated_fence_is_treated_as_quoted_to_the_end()
    {
        Assert.Empty(Stages.PullsFor(24, null, [Pull(111, "chore: x", "```\nissue #24")]));
    }

    [Fact]
    public void A_title_mention_is_never_suppressed_by_quoting() =>
        Assert.Equal([28], Stages.PullsFor(24, null,
            [Pull(28, "feat: closes #24", "```\nnothing\n```")]).Select(p => p.Number));

    [Fact]
    public void Matches_nothing_when_the_item_has_neither_an_issue_nor_a_spec() =>
        Assert.Empty(Stages.PullsFor(null, null, [Pull(1, "anything", "#24 spec 006")]));

    [Fact]
    public void A_pull_request_mentioning_a_different_spec_is_not_matched() =>
        Assert.Empty(Stages.PullsFor(null, Spec(6), [Pull(34, "t", "implements spec 007")]));

    // ---- attaching run conclusions ---------------------------------------------------------

    [Fact]
    public void Finds_the_run_for_a_merge_commit()
    {
        var pull = Pull(107, "t", merged: true, sha: "abc123");
        Assert.Equal("success", Stages.RunConclusionFor(pull, [Run("abc123", "success")]));
    }

    // Null is "no run in the recent window", never "failed": `gh run list` is capped at 40, so an
    // older merge legitimately has none and must not be reported as a failure.
    [Fact]
    public void Reports_null_when_no_run_matches_rather_than_a_failure()
    {
        var pull = Pull(12, "t", merged: true, sha: "old999");
        Assert.Null(Stages.RunConclusionFor(pull, [Run("abc123", "success")]));
    }

    [Fact]
    public void Reports_null_when_the_pull_request_has_no_merge_commit() =>
        Assert.Null(Stages.RunConclusionFor(Pull(99, "t"), [Run("abc123", "success")]));

    [Fact]
    public void A_failure_on_the_same_commit_outweighs_another_workflows_success()
    {
        var pull = Pull(105, "t", merged: true, sha: "abc123");
        var conclusion = Stages.RunConclusionFor(pull,
            [Run("abc123", "success"), Run("abc123", "failure")]);
        Assert.Equal("failure", conclusion);
    }

    // #105 was merged with a check still pending. That is a real state and must be visible.
    [Fact]
    public void An_unfinished_run_reads_as_pending()
    {
        var pull = Pull(105, "t", merged: true, sha: "abc123");
        var conclusion = Stages.RunConclusionFor(pull,
            [Run("abc123", "success"), Run("abc123", null, "in_progress")]);
        Assert.Equal("pending", conclusion);
    }

    // ---- deriving the stages ---------------------------------------------------------------

    private static PullRef Merged(int n, string? conclusion) =>
        new(n, "t", null, true, conclusion);

    [Fact]
    public void A_shipped_item_reaches_every_stage()
    {
        var states = Stages.Derive(24, Spec(6), [Merged(28, "success")], githubAvailable: true);
        Assert.All(states, s => Assert.True(s.Reached));
        Assert.Equal(Stage.Shipped, Stages.Furthest(states));
    }

    [Fact]
    public void An_item_with_no_spec_stops_at_Request()
    {
        var states = Stages.Derive(99, null, [], githubAvailable: true);
        Assert.Equal(Stage.Request, Stages.Furthest(states));
        Assert.Equal("no spec names this", states.Single(s => s.Stage == Stage.Analyze).Evidence);
    }

    // The distinction the whole GitHubAvailable flag exists for. "No pull requests" and "could
    // not ask GitHub" look identical on screen unless the derivation keeps them apart.
    [Fact]
    public void Unreachable_GitHub_is_not_reported_as_an_absence_of_pull_requests()
    {
        var offline = Stages.Derive(24, Spec(6), [], githubAvailable: false);
        var online = Stages.Derive(24, Spec(6), [], githubAvailable: true);

        Assert.Equal("could not reach GitHub", offline.Single(s => s.Stage == Stage.Build).Evidence);
        Assert.Equal("no pull requests reference this", online.Single(s => s.Stage == Stage.Build).Evidence);
    }

    [Fact]
    public void A_merged_pull_request_with_a_failing_run_does_not_reach_Verify()
    {
        var states = Stages.Derive(24, Spec(6), [Merged(28, "failure")], githubAvailable: true);
        var verify = states.Single(s => s.Stage == Stage.Verify);
        Assert.False(verify.Reached);
        Assert.Contains("#28", verify.Evidence);
        Assert.Equal(Stage.Build, Stages.Furthest(states));
    }

    [Fact]
    public void An_open_pull_request_reaches_Build_but_not_Verify()
    {
        var states = Stages.Derive(24, Spec(6, status: "Approved"),
            [new PullRef(28, "t", null, Merged: false, null)], githubAvailable: true);

        Assert.True(states.Single(s => s.Stage == Stage.Build).Reached);
        Assert.False(states.Single(s => s.Stage == Stage.Verify).Reached);
        Assert.Equal(Stage.Build, Stages.Furthest(states));
    }

    [Fact]
    public void Verify_says_so_when_a_merge_is_older_than_the_run_window()
    {
        var states = Stages.Derive(24, Spec(6), [Merged(12, null)], githubAvailable: true);
        var verify = states.Single(s => s.Stage == Stage.Verify);
        Assert.True(verify.Reached);
        Assert.Contains("conclusion unknown", verify.Evidence);
    }

    // Verify carries a caveat because `main` has no branch protection: a merge does not prove a
    // review happened. A stage that overstates its certainty is the defect this view exists to
    // avoid, so the caveat is part of the contract, not decoration.
    [Fact]
    public void Verify_admits_what_a_merge_does_not_prove()
    {
        var states = Stages.Derive(24, Spec(6), [Merged(28, "success")], githubAvailable: true);
        var verify = states.Single(s => s.Stage == Stage.Verify);
        Assert.NotNull(verify.Caveat);
        Assert.Contains("Spec 008 says the fix is a `Spec:` trailer", states.Single(s => s.Stage == Stage.Build).Caveat!);
        Assert.Contains("no branch protection", verify.Caveat);
    }

    // A spec marked Shipped with no pull requests behind it must not read as done.
    [Fact]
    public void A_gap_in_the_middle_stops_the_furthest_stage()
    {
        var states = Stages.Derive(24, Spec(6, status: "Shipped"), [], githubAvailable: true);

        Assert.True(states.Single(s => s.Stage == Stage.Shipped).Reached);
        Assert.Equal(Stage.Analyze, Stages.Furthest(states));
    }
}
