using Dashboard.Infrastructure;

namespace Dashboard.Features.Products;

/// <param name="Headline">The bold lead-in of the bullet — the rule in one line.</param>
/// <param name="Detail">The rest of the bullet: why it exists. Empty when the bullet has none.</param>
public sealed record HardRule(string Headline, string Detail);

/// <param name="RulesState">
/// Why there are no rules, when there are none. Three outcomes, kept apart on purpose: a product
/// with no `CLAUDE.md` at all, one whose `CLAUDE.md` has no hard-rules section, and one that
/// genuinely lists none. Collapsing them into an empty list would read as "this product has no
/// rules" when the truth is "nobody has written them down".
/// </param>
public sealed record ProductPanel(
    string Name,
    IReadOnlyList<HardRule> Rules,
    string RulesState,
    string? RulesPath,
    IReadOnlyList<PullSummary> OpenPulls,
    int MergedCount,
    bool GitHubAvailable,
    string? GitHubError);

public sealed record PullSummary(int Number, string Title, string? Url, DateTimeOffset? CreatedAt);

/// <summary>Query: one product's hard rules and its pull-request activity.</summary>
/// <remarks>
/// Separate from <see cref="ListProducts"/> on purpose. That handler reads no GitHub and no
/// per-product `CLAUDE.md`, so the list stays cheap and cannot be made to depend on the network;
/// this one is asked for when a product is selected.
/// </remarks>
public sealed record GetProductPanel(string Name);

public sealed class GetProductPanelHandler(RepoFiles files, GitHubReader github)
{
    public async Task<ProductPanel?> Handle(GetProductPanel query, CancellationToken ct = default)
    {
        // The name reaches a file path, so it is matched against the directories on disk rather
        // than trusted. `RepoFiles.Resolve` confines the read as well; this is the first of the two.
        var name = files.ListDirectories("products")
            .FirstOrDefault(n => string.Equals(n, query.Name, StringComparison.OrdinalIgnoreCase));
        if (name is null) return null;

        var path = $"products/{name}/CLAUDE.md";
        var (rules, state) = files.Exists(path)
            ? Rules(files.ReadLines(path))
            : ([], $"{name} has no CLAUDE.md");

        var snapshot = await github.SnapshotAsync(ct);
        var touching = snapshot.Pulls.Where(p => Touches(p, name)).ToList();

        return new ProductPanel(
            Name: name,
            Rules: rules,
            RulesState: state,
            RulesPath: files.Exists(path) ? path : null,
            OpenPulls: touching
                .Where(p => !p.Merged && p.State.Equals("OPEN", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => p.Number)
                .Select(p => new PullSummary(p.Number, p.Title, p.Url, p.CreatedAt))
                .ToList(),
            MergedCount: touching.Count(p => p.Merged),
            GitHubAvailable: snapshot.Available,
            GitHubError: snapshot.Error);
    }

    /// <summary>Whether a pull request touched this product, by the paths in it.</summary>
    internal static bool Touches(GhPull pull, string name) =>
        pull.Paths.Any(p =>
            p.StartsWith($"products/{name}/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The bullets under the `## Hard rules…` heading, with their continuation lines joined.
    /// </summary>
    /// <remarks>
    /// Read from the file rather than restated here, so the dashboard cannot drift from the rules
    /// an agent actually loads. The heading is matched on a prefix because products word it
    /// differently ("Hard rules for this product"); a product that renames it loses the panel and
    /// is told so, rather than showing an empty list that reads as "no rules".
    /// </remarks>
    internal static (IReadOnlyList<HardRule> Rules, string State) Rules(IEnumerable<string> lines)
    {
        var rules = new List<HardRule>();
        var inSection = false;
        var sawSection = false;
        var current = new List<string>();

        void Flush()
        {
            if (current.Count == 0) return;
            var text = string.Join(" ", current.Select(l => l.Trim())).Trim();
            current.Clear();
            if (text.Length == 0) return;
            var (headline, detail) = Split(text);
            rules.Add(new HardRule(headline, detail));
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                inSection = line.Contains("Hard rules", StringComparison.OrdinalIgnoreCase);
                sawSection |= inSection;
                continue;
            }
            if (!inSection) continue;

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                Flush();
                current.Add(line[2..]);
            }
            else if (current.Count > 0 && line.StartsWith("  ", StringComparison.Ordinal))
            {
                // A continuation of the bullet above. Without this every wrapped rule would be
                // truncated at the first line break, which is where the reason usually starts.
                current.Add(line);
            }
            else if (line.Trim().Length == 0)
            {
                Flush();
            }
        }
        Flush();

        var state = !sawSection
            ? "this product's CLAUDE.md has no \"Hard rules\" section"
            : rules.Count == 0
                ? "the \"Hard rules\" section is empty"
                : $"{rules.Count} rules from CLAUDE.md";
        return (rules, state);
    }

    /// <summary>Splits `**Headline.** detail` into its two parts.</summary>
    private static (string Headline, string Detail) Split(string text)
    {
        if (!text.StartsWith("**", StringComparison.Ordinal)) return (text, "");
        var end = text.IndexOf("**", 2, StringComparison.Ordinal);
        return end < 0
            ? (text, "")
            : (text[2..end].Trim(), text[(end + 2)..].Trim());
    }
}
