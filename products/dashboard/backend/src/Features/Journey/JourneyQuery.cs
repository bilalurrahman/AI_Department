using Dashboard.Features.Drafts;
using Dashboard.Features.Products;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Journey;

public sealed record JourneyView(
    IReadOnlyList<JourneyItem> Items,
    bool GitHubAvailable,
    string? GitHubError);

/// <summary>Query: every item of work with its derived stage. Optionally one product only.</summary>
public sealed record ListJourney(string? Product = null);

public sealed class ListJourneyHandler(RepoFiles files, GitHubReader github, DraftStore drafts)
{
    public async Task<JourneyView> Handle(ListJourney query, CancellationToken ct = default)
    {
        var snapshot = await github.SnapshotAsync(ct);
        var specs = ListProductsHandler.AllSpecs(files);
        var productNames = files.ListDirectories("products");

        var items = new List<JourneyItem>();
        var claimed = new HashSet<string>();

        // Drafts first: they are the newest thing the owner wrote and the only items they can act
        // on from here. A promoted draft is skipped — GitHub owns it from then on, so it arrives
        // below as an issue instead and cannot appear twice with two titles.
        foreach (var draft in drafts.All().Where(d => !d.Promoted))
        {
            items.Add(new JourneyItem(
                Id: $"draft-{draft.Id}",
                Source: "draft",
                IssueNumber: null,
                Title: draft.Title,
                Product: draft.Product,
                Spec: null,
                Pulls: [],
                Furthest: Stage.Request,
                Stages: Stages.DraftStages(draft.Kind.ToString().ToLowerInvariant()),
                DraftId: draft.Id));
        }

        // An issue is the start of a journey, so issues come first and a spec that names one is
        // attached to it rather than listed again.
        foreach (var issue in snapshot.Issues.OrderByDescending(i => i.Number))
        {
            var spec = specs.FirstOrDefault(s => s.TicketNumber == issue.Number);
            if (spec is not null) claimed.Add(spec.Path);
            items.Add(Build($"issue-{issue.Number}", "issue", issue.Number, issue.Title,
                spec, ResolveProduct(spec, productNames, snapshot, issue.Number), snapshot));
        }

        // Specs with no issue behind them. Without this, the four specs the owner asked for
        // directly would be missing from a view whose job is to show everything.
        foreach (var spec in specs.Where(s => !claimed.Contains(s.Path)).OrderByDescending(s => s.Number))
        {
            items.Add(Build($"spec-{spec.Number}", "spec", spec.TicketNumber, spec.Title,
                spec, ResolveProduct(spec, productNames, snapshot, spec.TicketNumber), snapshot));
        }

        var filtered = query.Product is { Length: > 0 } p
            ? items.Where(i => string.Equals(i.Product, p, StringComparison.OrdinalIgnoreCase)).ToList()
            : items;

        return new JourneyView(filtered, snapshot.Available, snapshot.Error);
    }

    private static JourneyItem Build(
        string id, string source, int? issueNumber, string title,
        Spec? spec, string product, GitHubSnapshot snapshot)
    {
        var pulls = Stages.PullsFor(issueNumber, spec, snapshot.Pulls)
            .Select(p => new PullRef(p.Number, p.Title, p.Url, p.Merged,
                Stages.RunConclusionFor(p, snapshot.Runs)))
            .ToList();

        var stages = Stages.Derive(issueNumber, spec, pulls, snapshot.Available);
        return new JourneyItem(id, source, issueNumber, title, product, spec, pulls,
            Stages.Furthest(stages), stages);
    }

    /// <summary>
    /// Which product an item belongs to. The spec header is authoritative; failing that, the paths
    /// a referencing pull request touched. "unassigned" when neither says, which is honest — an
    /// issue filed before any spec genuinely has no product yet.
    /// </summary>
    private static string ResolveProduct(
        Spec? spec, IReadOnlyList<string> productNames, GitHubSnapshot snapshot, int? issueNumber)
    {
        // The directory name is the canonical product key, not the spec's spelling of it. The
        // specs say "Songs" where the directory is "songs", and returning the header's casing here
        // made journey items group under a different key than the products view used.
        if (spec is not null
            && productNames.FirstOrDefault(n =>
                string.Equals(n, spec.Product, StringComparison.OrdinalIgnoreCase)) is { } match)
        {
            return match;
        }

        var touched = Stages.PullsFor(issueNumber, spec, snapshot.Pulls)
            .SelectMany(p => p.Paths)
            .Select(path => path.Split('/'))
            .Where(parts => parts.Length > 2 && parts[0] == "products")
            .Select(parts => parts[1])
            .GroupBy(n => n)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault()?.Key;

        return touched ?? spec?.Product ?? "unassigned";
    }
}
