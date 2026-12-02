using System.Text.RegularExpressions;
using Dashboard.Features.Journey;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Pipeline;

/// <summary>
/// What a merged pull request was, from its conventional-commit type.
/// <c>Unlabelled</c> is a title that does not start with a recognised type: shown in its own group
/// rather than guessed into one of the others, for the same reason an orphan spec is shown — a
/// title that does not follow the convention is otherwise invisible.
/// </summary>
public enum ChangeKind
{
    Feature,
    Fix,
    Chore,
    Unlabelled,
}

/// <param name="Subject">The title with its <c>type(scope):</c> prefix removed — what changed.</param>
/// <param name="RunResult">
/// Null when no run for this merge commit is inside the run window. Never "failed".
/// </param>
public sealed record ReleaseEntry(
    int Number,
    string Title,
    string Subject,
    string? Scope,
    ChangeKind Kind,
    string? Url,
    DateTimeOffset? MergedAt,
    IReadOnlyList<string> Products,
    int? SpecNumber,
    string? RunResult);

/// <param name="Boundary">
/// Why these notes are not "a release". Said in the view rather than left for the reader to
/// assume, because a list headed "release notes" implies a cut that this repository cannot make.
/// </param>
public sealed record ReleaseNotesView(
    IReadOnlyList<ReleaseEntry> Features,
    IReadOnlyList<ReleaseEntry> Fixes,
    IReadOnlyList<ReleaseEntry> Chores,
    IReadOnlyList<ReleaseEntry> Unlabelled,
    int Total,
    string Boundary,
    bool GitHubAvailable,
    string? GitHubError);

public static partial class ReleaseNotes
{
    // `feat(dashboard): subject`, `fix: subject`, `feat(songs)!: subject`. The scope is optional
    // and so is the `!`, which this repository does not use but conventional commits allow.
    [GeneratedRegex(@"^(?<type>[a-z]+)(?:\((?<scope>[^)]*)\))?!?:\s*(?<subject>.+)$",
        RegexOptions.IgnoreCase)]
    private static partial Regex Conventional();

    // A trailing marker this repository puts on titles, e.g. "docs(progress): … [docs]". Stripped
    // from the subject: it repeats the type and reads as part of the sentence otherwise.
    [GeneratedRegex(@"\s*\[(?:docs|chore|ci|skip[- ]?tests?)\]\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingMarker();

    /// <remarks>
    /// `perf` groups with fixes, not features: it changes no behaviour the reader asked for. Every
    /// other housekeeping type groups as a chore. An unknown type is never guessed — see
    /// <see cref="ChangeKind.Unlabelled"/>.
    /// </remarks>
    internal static ChangeKind KindOf(string type) => type.ToLowerInvariant() switch
    {
        "feat" or "feature" => ChangeKind.Feature,
        "fix" or "perf" => ChangeKind.Fix,
        "chore" or "ci" or "docs" or "build" or "refactor" or "test" or "style" or "revert"
            => ChangeKind.Chore,
        _ => ChangeKind.Unlabelled,
    };

    internal static (ChangeKind Kind, string? Scope, string Subject) Parse(string title)
    {
        var match = Conventional().Match(title);
        if (!match.Success) return (ChangeKind.Unlabelled, null, TrailingMarker().Replace(title, ""));

        var kind = KindOf(match.Groups["type"].Value);
        // An unrecognised type is not a scope-and-subject either: `WIP: something` would otherwise
        // be presented as a parsed change with a confident subject.
        if (kind == ChangeKind.Unlabelled)
        {
            return (kind, null, TrailingMarker().Replace(title, ""));
        }

        var scope = match.Groups["scope"].Success && match.Groups["scope"].Value.Length > 0
            ? match.Groups["scope"].Value
            : null;
        return (kind, scope, TrailingMarker().Replace(match.Groups["subject"].Value, "").Trim());
    }

    /// <summary>The products a pull request touched, from the paths in it.</summary>
    internal static IReadOnlyList<string> ProductsIn(GhPull pull) =>
        pull.Paths
            .Select(path => path.Split('/'))
            .Where(parts => parts.Length > 2 && parts[0] == "products")
            .Select(parts => parts[1])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static ReleaseEntry ToEntry(GhPull pull, IReadOnlyList<GhRun> runs)
    {
        var (kind, scope, subject) = Parse(pull.Title);
        return new ReleaseEntry(
            Number: pull.Number,
            Title: pull.Title,
            Subject: subject,
            Scope: scope,
            Kind: kind,
            Url: pull.Url,
            MergedAt: pull.MergedAt,
            Products: ProductsIn(pull),
            // The journey view's matcher, not a second one, so the two views cannot disagree.
            SpecNumber: Stages.SpecNumberIn($"{pull.Title}\n{pull.Body}"),
            RunResult: Stages.RunConclusionFor(pull, runs));
    }

    /// <summary>
    /// Merged pull requests, newest first, grouped by what they were. Optionally one product only,
    /// matched on the paths the pull request touched rather than on its scope: a scope is a label
    /// somebody typed, and the paths are what changed.
    /// </summary>
    public static ReleaseNotesView Build(GitHubSnapshot snapshot, string? product)
    {
        var entries = snapshot.Pulls
            .Where(p => p.Merged)
            .Select(p => ToEntry(p, snapshot.Runs))
            .Where(e => product is not { Length: > 0 }
                || e.Products.Contains(product, StringComparer.OrdinalIgnoreCase))
            .OrderByDescending(e => e.MergedAt ?? DateTimeOffset.MinValue)
            .ToList();

        IReadOnlyList<ReleaseEntry> Of(ChangeKind kind) => entries.Where(e => e.Kind == kind).ToList();

        return new ReleaseNotesView(
            Features: Of(ChangeKind.Feature),
            Fixes: Of(ChangeKind.Fix),
            Chores: Of(ChangeKind.Chore),
            Unlabelled: Of(ChangeKind.Unlabelled),
            Total: entries.Count,
            Boundary: "This repository has no git tag and no GitHub release, so there is no "
                + "boundary to cut notes on. This is everything merged, newest first. The run "
                + "result next to each entry is the workflow conclusion on its merge commit, and "
                + "blank means no run of it is still in GitHub's recent window — not that it failed.",
            GitHubAvailable: snapshot.Available,
            GitHubError: snapshot.Error);
    }
}
