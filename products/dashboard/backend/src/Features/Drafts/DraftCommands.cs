using Dashboard.Infrastructure;

namespace Dashboard.Features.Drafts;

// Commands change state; the queries in Products and Journey cannot. Keeping them in separate
// types is the CQRS half of ADR 0008 that was kept, and it is why no read path can write a status.

public sealed record CreateDraft(NewDraft Input);

public sealed record PromoteDraft(long Id);

public sealed record DeleteDraft(long Id);

/// <param name="SkippedLabels">
/// Labels that do not exist in the repository and were therefore not applied. Reported rather than
/// created: creating labels is a change to the repository the owner did not ask for when they
/// clicked Promote.
/// </param>
public sealed record PromoteResult(
    bool Ok,
    Draft? Draft,
    int? IssueNumber,
    string? Error,
    IReadOnlyList<string> SkippedLabels);

public sealed class DraftHandlers(DraftStore store, RepoFiles files, IGh gh, GitHubReader github)
{
    public (Draft? Draft, string? Error) Handle(CreateDraft command)
    {
        var (valid, error) = DraftValidation.Check(command.Input, files.ListDirectories("products"));
        return valid is null ? (null, error) : (store.Add(valid), null);
    }

    public (bool Ok, string? Error) Handle(DeleteDraft command)
    {
        var draft = store.Get(command.Id);
        if (draft is null) return (false, "no such draft");
        if (draft.Promoted)
        {
            return (false,
                $"this draft is issue #{draft.IssueNumber} on GitHub. Deleting it here would leave "
                + "the issue with no record of where it came from — close the issue instead.");
        }
        return (store.Delete(command.Id), null);
    }

    /// <summary>
    /// Creates a GitHub issue from a draft and records its number.
    /// </summary>
    /// <remarks>
    /// The one outward-facing action in this application, and it only ever runs because the owner
    /// pressed the button. Order matters: the issue is created first and the local row updated
    /// second. The reverse would risk marking a draft promoted when no issue exists, which is a
    /// lie the dashboard could never detect. The failure left by this order — an issue created but
    /// not recorded — is visible, because the issue is on GitHub for anyone to see, and the error
    /// returned here names its number.
    /// </remarks>
    public async Task<PromoteResult> Handle(PromoteDraft command, CancellationToken ct = default)
    {
        var draft = store.Get(command.Id);
        if (draft is null) return Failed("no such draft");

        // Checked before the call, and again by the store's WHERE clause afterwards. This one is
        // for the message; that one is what actually prevents a second issue.
        if (draft.Promoted)
        {
            return Failed($"already promoted to issue #{draft.IssueNumber}");
        }

        if (!gh.Available)
        {
            return Failed("the gh CLI is not available or not signed in — run `gh auth login`. "
                          + "The draft is untouched.");
        }

        var wanted = new[] { $"product:{draft.Product}", $"type:{draft.Kind.ToString().ToLowerInvariant()}" };
        var (existing, labelError) = await ExistingLabelsAsync(ct);
        if (labelError is not null) return Failed(labelError);

        var apply = wanted.Where(existing.Contains).ToList();
        var skipped = wanted.Where(l => !existing.Contains(l)).ToList();

        // Every value crosses as its own argv element. The title and body are the owner's text and
        // are never interpolated into a command string — see GhArgvTests.
        var args = new List<string> { "issue", "create", "--title", draft.Title, "--body", draft.Body };
        foreach (var label in apply)
        {
            args.Add("--label");
            args.Add(label);
        }

        var result = await gh.RunAsync(args, ct);
        if (!result.Ok) return Failed(result.Error ?? "gh could not create the issue", skipped);

        var number = IssueNumberFrom(result.Stdout);
        if (number is null)
        {
            return Failed(
                "the issue was created but gh did not return a URL, so its number could not be "
                + $"recorded. Check the repository's issues for \"{draft.Title}\" and link it by hand.",
                skipped);
        }

        if (!store.MarkPromoted(draft.Id, number.Value))
        {
            return Failed(
                $"issue #{number} was created, but this draft had already been promoted by then. "
                + "The new issue is not linked to anything — close it if it is a duplicate.",
                skipped);
        }

        // The draft is now a pointer: GitHub owns the title and body from here.
        github.Invalidate();
        return new PromoteResult(true, store.Get(draft.Id), number, null, skipped);

        PromoteResult Failed(string error, IReadOnlyList<string>? skippedLabels = null) =>
            new(false, draft, null, error, skippedLabels ?? []);
    }

    private async Task<(HashSet<string> Labels, string? Error)> ExistingLabelsAsync(CancellationToken ct)
    {
        var result = await gh.RunAsync(["label", "list", "--limit", "200", "--json", "name"], ct);
        var (labels, error) = GhJson.List<GhLabel>(result);
        return error is not null
            ? ([], $"could not read the repository's labels: {error}")
            : (labels.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase), null);
    }

    /// <summary>
    /// `gh issue create` prints the new issue's URL. The trailing path segment is its number.
    /// </summary>
    internal static int? IssueNumberFrom(string stdout)
    {
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            var trimmed = line.Trim().TrimEnd('/');
            var slash = trimmed.LastIndexOf('/');
            if (slash >= 0 && int.TryParse(trimmed[(slash + 1)..], out var number) && number > 0)
            {
                return number;
            }
        }
        return null;
    }
}
