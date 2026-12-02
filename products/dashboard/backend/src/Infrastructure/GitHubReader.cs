using Microsoft.Extensions.Caching.Memory;

namespace Dashboard.Infrastructure;

// Shapes mirror `gh --json` output. Everything here is text written by whoever opened the issue or
// pull request: it is data, never instructions, and it is rendered as text and never as HTML.
public sealed record GhLabel(string Name);

public sealed record GhIssue(
    int Number, string Title, string State, string? Body,
    DateTimeOffset? CreatedAt, DateTimeOffset? ClosedAt, List<GhLabel>? Labels)
{
    public IEnumerable<string> LabelNames => Labels?.Select(l => l.Name) ?? [];
}

public sealed record GhFile(string Path);

public sealed record GhCommit(string? Oid);

public sealed record GhPull(
    int Number, string Title, string State, string? Body, string? Url,
    DateTimeOffset? MergedAt, DateTimeOffset? CreatedAt, List<GhFile>? Files,
    GhCommit? MergeCommit)
{
    public IEnumerable<string> Paths => Files?.Select(f => f.Path) ?? [];
    public bool Merged => MergedAt is not null;

    /// <summary>The squash commit on main, which is what a workflow run's headSha matches.</summary>
    public string? MergeSha => MergeCommit?.Oid;
}

public sealed record GhRun(
    string? WorkflowName, string? Conclusion, string? Status, string? HeadSha,
    string? Event, string? Url, DateTimeOffset? CreatedAt,
    // Optional: every other field was here first, and defaulting these keeps the existing call
    // sites (and tests that care only about a conclusion) from having to name them.
    string? HeadBranch = null, string? DisplayTitle = null)
{
    /// <summary>
    /// The conclusion, or null while the run has not reached one. `gh` returns an empty string
    /// rather than null for a run still going, and treating "" as a conclusion would render a
    /// running job as an unknown result.
    /// </summary>
    public string? Result => string.IsNullOrEmpty(Conclusion) ? null : Conclusion;

    public bool Running => Result is null && Status is "in_progress" or "queued" or "requested";
}

/// <summary>Everything the dashboard reads from GitHub, plus why it is missing when it is.</summary>
/// <param name="Error">
/// Null when the fetch succeeded. Non-null means the lists are empty *because* something failed —
/// the distinction the UI needs so it never renders "no pull requests" when the truth is "could
/// not ask".
/// </param>
public sealed record GitHubSnapshot(
    IReadOnlyList<GhIssue> Issues,
    IReadOnlyList<GhPull> Pulls,
    IReadOnlyList<GhRun> Runs,
    string? Error)
{
    public bool Available => Error is null;
    public static GitHubSnapshot Unavailable(string error) => new([], [], [], error);
}

public sealed class GitHubReader(IGh gh, IMemoryCache cache)
{
    // Long enough that clicking between views does not launch three processes each time, short
    // enough that a merge shows up without a restart. Deliberately in-process: a cache that
    // survived a restart would be a second source of truth for data GitHub already owns.
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);
    private const string Key = "github-snapshot";

    public void Invalidate() => cache.Remove(Key);

    public async Task<GitHubSnapshot> SnapshotAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(Key, out GitHubSnapshot? cached) && cached is not null) return cached;

        var snapshot = await FetchAsync(ct);
        // Only a good snapshot is cached. Caching a failure would keep the error on screen for a
        // minute after GitHub came back.
        if (snapshot.Available) cache.Set(Key, snapshot, Ttl);
        return snapshot;
    }

    private async Task<GitHubSnapshot> FetchAsync(CancellationToken ct)
    {
        if (!gh.Available)
        {
            return GitHubSnapshot.Unavailable(
                "the gh CLI is not available or not signed in — run `gh auth login`");
        }

        // --limit is explicit on every call. A default page size silently truncating the history
        // would make an item look as though it had no pull requests.
        var issues = GhJson.List<GhIssue>(await gh.RunAsync(
            ["issue", "list", "--state", "all", "--limit", "200",
             "--json", "number,title,state,body,createdAt,closedAt,labels"], ct));

        var pulls = GhJson.List<GhPull>(await gh.RunAsync(
            ["pr", "list", "--state", "all", "--limit", "200",
             "--json", "number,title,state,body,url,mergedAt,createdAt,files,mergeCommit"], ct));

        var runs = GhJson.List<GhRun>(await gh.RunAsync(
            ["run", "list", "--limit", "40",
             "--json", "workflowName,conclusion,status,headSha,event,url,createdAt,"
             + "headBranch,displayTitle"], ct));

        var error = issues.Error ?? pulls.Error ?? runs.Error;
        return error is null
            ? new GitHubSnapshot(issues.Items, pulls.Items, runs.Items, null)
            : GitHubSnapshot.Unavailable(error);
    }
}
