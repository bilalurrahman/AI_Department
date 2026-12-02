using System.Text.RegularExpressions;
using Dashboard.Features.Products;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Journey;

/// <summary>
/// How far a piece of work has got. Each stage is <em>derived</em> from evidence that exists
/// elsewhere — an issue, a spec header, a pull request, a workflow run — and the dashboard stores
/// none of it (spec 008, requirement 1).
/// </summary>
/// <remarks>
/// Spec 008 lists six stages, ending Verify -> Deploy -> Shipped. There are five here, and the
/// missing one is Deploy: what actually deploys anything is the `smoke` job inside the CI workflow
/// (ADR 0007 makes the local container stack the deployment target), and `gh run list` reports a
/// workflow's conclusion, not its jobs. Reading job level needs one API call per run, which
/// belongs with the pipeline view. Showing a Deploy stage that was really "CI passed" would be a
/// claim the data does not support, so Deploy is folded into Verify and named in the UI.
/// </remarks>
public enum Stage
{
    Request = 0,
    Analyze = 1,
    Build = 2,
    Verify = 3,
    Shipped = 4,
}

/// <param name="Reached">Whether the work got this far.</param>
/// <param name="Evidence">What says so, in the owner's words, with no inference added.</param>
/// <param name="Caveat">
/// Why this stage proves less than its name suggests, where that is true. Rendered next to it: a
/// stage that overstates its own certainty is the defect this whole dashboard exists to avoid.
/// </param>
public sealed record StageState(Stage Stage, bool Reached, string Evidence, string? Caveat = null);

public sealed record PullRef(int Number, string Title, string? Url, bool Merged, string? RunConclusion);

/// <param name="Source">`draft`, `issue` or `spec` — where this item was found.</param>
/// <param name="DraftId">
/// Set only for an un-promoted draft, and it is what the UI needs to promote or delete one. A
/// promoted draft is never an item of source `draft`: it arrives as its issue instead, because
/// GitHub owns the text from the moment promotion succeeds.
/// </param>
public sealed record JourneyItem(
    string Id,
    string Source,
    int? IssueNumber,
    string Title,
    string Product,
    Spec? Spec,
    IReadOnlyList<PullRef> Pulls,
    Stage Furthest,
    IReadOnlyList<StageState> Stages,
    long? DraftId = null);

public static partial class Stages
{
    // "#24" as a standalone token. \b alone would also match inside "#240".
    private static Regex Mention(int number) =>
        new($@"(?<![\w#]){Regex.Escape("#" + number)}(?![\d])", RegexOptions.None);

    // "spec 006", "spec-006", "specs/006-favourite-songs.md", "006-favourite"
    [GeneratedRegex(@"spec[s]?[\s\-/]*0*(\d{1,3})\b", RegexOptions.IgnoreCase)]
    private static partial Regex SpecMention();

    // A fenced code block, and a blockquote line. Quoted material is where a pull request cites
    // *other* items as examples, so a mention inside one is not a claim about this pull request.
    [GeneratedRegex(@"^```.*?(^```|\z)", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex FencedBlock();

    [GeneratedRegex(@"^\s*>.*$", RegexOptions.Multiline)]
    private static partial Regex QuotedLine();

    /// <summary>
    /// Quoted material removed, so examples cited in a pull request do not read as its own
    /// references.
    /// </summary>
    /// <remarks>
    /// Found by running slice 1 against this repository: PR #109's body quoted specs 005 and 006
    /// inside a code fence to show what the old prose links looked like, and that was enough to
    /// attach it to issues #21 and #24. A wrong link is worse than a missing one, because it makes
    /// a stage's claim false.
    /// </remarks>
    internal static string Unquoted(string? body) =>
        body is null ? "" : QuotedLine().Replace(FencedBlock().Replace(body, "\n"), "\n");

    /// <summary>
    /// The spec number this text names, or null. Quoted material is ignored, as everywhere else.
    /// </summary>
    /// <remarks>
    /// Used by the Pipeline slice as well as this one — a deliberate cross-slice call, so that the
    /// release notes and the journey view agree about which spec a pull request belongs to. A
    /// second copy of the regex is how the two views would start disagreeing.
    /// </remarks>
    public static int? SpecNumberIn(string text)
    {
        foreach (var m in SpecMention().Matches(Unquoted(text)).Cast<Match>())
        {
            if (int.TryParse(m.Groups[1].Value, out var n)) return n;
        }
        return null;
    }

    /// <summary>
    /// Pull requests that name this item. Best effort by nature, and spec 008 says so: a pull
    /// request that mentions neither its issue nor its spec cannot be linked, and the UI reports
    /// "no pull requests reference this" rather than implying none exist.
    /// </summary>
    public static IReadOnlyList<GhPull> PullsFor(
        int? issueNumber, Spec? spec, IReadOnlyList<GhPull> pulls)
    {
        if (issueNumber is null && spec is null) return [];

        return pulls.Where(p =>
        {
            var text = $"{p.Title}\n{Unquoted(p.Body)}";

            // Never match a pull request against its own number: PR bodies here routinely cite
            // earlier PRs ("#100 added ..."), and if an issue happened to share that number the
            // link would be invented.
            if (issueNumber is { } n && n != p.Number && Mention(n).IsMatch(text)) return true;

            if (spec is not null)
            {
                foreach (var m in SpecMention().Matches(text).Cast<Match>())
                {
                    if (int.TryParse(m.Groups[1].Value, out var sn) && sn == spec.Number) return true;
                }
            }
            return false;
        })
        .OrderBy(p => p.Number)
        .ToList();
    }

    /// <summary>Conclusion of the workflow run for a merged pull request's squash commit.</summary>
    /// <returns>
    /// The conclusion, or null when no run matched. Null means "not found in the recent run
    /// window", never "failed" — `gh run list` is capped, so older merges legitimately have none.
    /// </returns>
    public static string? RunConclusionFor(GhPull pull, IReadOnlyList<GhRun> runs)
    {
        if (pull.MergeSha is not { Length: > 0 } sha) return null;
        var matching = runs
            .Where(r => string.Equals(r.HeadSha, sha, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matching.Count == 0) return null;
        // A failure anywhere across the workflows on that commit is what matters, so it wins over
        // a success reported by a different workflow on the same SHA.
        if (matching.Any(r => r.Conclusion is "failure" or "timed_out" or "cancelled")) return "failure";
        if (matching.Any(r => r.Conclusion is null or "" || r.Status is "in_progress" or "queued")) return "pending";
        return matching.All(r => r.Conclusion == "success") ? "success" : "mixed";
    }

    /// <summary>
    /// A draft's stages. Request only, and every later stage explicitly not reached.
    /// </summary>
    /// <remarks>
    /// A draft has no issue, no spec, no pull request and no run, so there is nothing to derive:
    /// it cannot reach a later stage and the UI must never let it look as though it had. Spec 008
    /// requires the `DRAFT — not on GitHub` badge for the same reason.
    /// </remarks>
    public static IReadOnlyList<StageState> DraftStages(string kind) =>
    [
        new(Stage.Request, true, $"draft ({kind}) — not on GitHub yet",
            "Only you can see this. Promote it to create a GitHub issue; nothing else in the "
            + "process can pick it up until you do."),
        new(Stage.Analyze, false, "no spec — promote this first"),
        new(Stage.Build, false, "not on GitHub"),
        new(Stage.Verify, false, "not on GitHub"),
        new(Stage.Shipped, false, "not on GitHub"),
    ];

    public static IReadOnlyList<StageState> Derive(
        int? issueNumber, Spec? spec, IReadOnlyList<PullRef> pulls, bool githubAvailable)
    {
        var states = new List<StageState>();

        states.Add(new StageState(Stage.Request, true,
            issueNumber is { } n ? $"issue #{n}" : "direct owner request (no ticket)"));

        states.Add(spec is null
            ? new StageState(Stage.Analyze, false, "no spec names this")
            : new StageState(Stage.Analyze, true, $"{spec.Path} — {spec.Status}"));

        if (!githubAvailable)
        {
            // Not "no pull requests". The difference is the whole point of the flag.
            states.Add(new StageState(Stage.Build, false, "could not reach GitHub"));
            states.Add(new StageState(Stage.Verify, false, "could not reach GitHub"));
        }
        else if (pulls.Count == 0)
        {
            states.Add(new StageState(Stage.Build, false, "no pull requests reference this"));
            states.Add(new StageState(Stage.Verify, false, "nothing to verify"));
        }
        else
        {
            var merged = pulls.Where(p => p.Merged).ToList();
            states.Add(new StageState(Stage.Build, true,
                $"{pulls.Count} pull request{(pulls.Count == 1 ? "" : "s")}: "
                + string.Join(", ", pulls.Select(p => "#" + p.Number)),
                "matched by mentions in the title and body, with quoted text ignored. Both "
                + "directions can be wrong: a PR naming neither its issue nor its spec is missing "
                + "from this list, and one that mentions a number in passing is in it. Spec 008 "
                + "says the fix is a `Spec:` trailer on PRs, not cleverer parsing."));

            var failed = merged.Where(p => p.RunConclusion == "failure").ToList();
            var unknown = merged.Where(p => p.RunConclusion is null).ToList();

            if (merged.Count == 0)
            {
                states.Add(new StageState(Stage.Verify, false, "no pull request merged yet"));
            }
            else if (failed.Count > 0)
            {
                states.Add(new StageState(Stage.Verify, false,
                    "merged with a failing run: " + string.Join(", ", failed.Select(p => "#" + p.Number))));
            }
            else
            {
                states.Add(new StageState(Stage.Verify, true,
                    $"{merged.Count} merged, CI green"
                    + (unknown.Count > 0
                        ? $" ({unknown.Count} older than the run window — conclusion unknown)"
                        : ""),
                    "`main` has no branch protection, so a merge does not prove a review happened "
                    + "or that every check had finished. Includes the `smoke` job that starts the "
                    + "container stack — spec 008's Deploy stage is folded in here."));
            }
        }

        var shipped = spec?.Status == "Shipped";
        states.Add(new StageState(Stage.Shipped, shipped,
            shipped ? $"{spec!.Path} says Shipped" : "spec does not say Shipped"));

        return states;
    }

    /// <summary>
    /// The furthest stage reached, counting only an unbroken run from Request. A later stage
    /// standing alone (a spec marked Shipped with no pull requests) must not read as completion.
    /// </summary>
    public static Stage Furthest(IReadOnlyList<StageState> states)
    {
        var furthest = Stage.Request;
        foreach (var s in states.OrderBy(s => s.Stage))
        {
            if (!s.Reached) break;
            furthest = s.Stage;
        }
        return furthest;
    }
}
