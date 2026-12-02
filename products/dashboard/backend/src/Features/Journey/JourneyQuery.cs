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

        // Which product each promoted draft was filed against. This is provenance recorded at the
        // time the owner chose it, not a status: it says where the request came from, never how far
        // it has got. Without it a promoted item has no product at all unless the repository has
        // `product:*` labels, and this one does not — so every promote dropped the item out of the
        // tab it was filed against. Found by promoting a real draft (#114), not by a test.
        var draftProducts = drafts.All()
            .Where(d => d.IssueNumber is not null)
            .GroupBy(d => d.IssueNumber!.Value)
            .ToDictionary(g => g.Key, g => g.First().Product);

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
                spec,
                ResolveProduct(spec, productNames, snapshot, issue.Number, issue, draftProducts),
                snapshot));
        }

        // Specs with no issue behind them. Without this, the four specs the owner asked for
        // directly would be missing from a view whose job is to show everything.
        foreach (var spec in specs.Where(s => !claimed.Contains(s.Path)).OrderByDescending(s => s.Number))
        {
            items.Add(Build($"spec-{spec.Number}", "spec", spec.TicketNumber, spec.Title,
                spec,
                ResolveProduct(spec, productNames, snapshot, spec.TicketNumber, null, draftProducts),
                snapshot));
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
    /// Which product an item belongs to, strongest evidence first: the spec header, a
    /// <c>product:</c> label on the issue, the paths a referencing pull request touched, then the
    /// product a promoted draft was filed against. "unassigned" when nothing says, which is honest
    /// — an issue filed before any spec genuinely has no product yet.
    /// </summary>
    private static string ResolveProduct(
        Spec? spec,
        IReadOnlyList<string> productNames,
        GitHubSnapshot snapshot,
        int? issueNumber,
        GhIssue? issue,
        IReadOnlyDictionary<int, string> draftProducts)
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

        // A `product:<name>` label is a deliberate statement on GitHub, so it beats inference from
        // paths. The repository has no such labels today and promote never creates one, but if the
        // owner adds them this is what makes them count.
        if (issue is not null)
        {
            foreach (var label in issue.LabelNames)
            {
                if (!label.StartsWith("product:", StringComparison.OrdinalIgnoreCase)) continue;
                var named = label["product:".Length..].Trim();
                if (productNames.FirstOrDefault(n =>
                        string.Equals(n, named, StringComparison.OrdinalIgnoreCase)) is { } labelled)
                {
                    return labelled;
                }
            }
        }

        var touched = Stages.PullsFor(issueNumber, spec, snapshot.Pulls)
            .SelectMany(p => p.Paths)
            .Select(path => path.Split('/'))
            .Where(parts => parts.Length > 2 && parts[0] == "products")
            .Select(parts => parts[1])
            .GroupBy(n => n)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault()?.Key;

        if (touched is not null) return touched;

        // Last: what the owner chose when they filed it. Only reachable for an issue this machine
        // promoted, and only when nothing on GitHub says otherwise.
        if (issueNumber is { } n
            && draftProducts.TryGetValue(n, out var filedAgainst)
            && productNames.FirstOrDefault(name =>
                string.Equals(name, filedAgainst, StringComparison.OrdinalIgnoreCase)) is { } fromDraft)
        {
            return fromDraft;
        }

        return spec?.Product ?? "unassigned";
    }
}
