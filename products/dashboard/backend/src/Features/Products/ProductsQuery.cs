using Dashboard.Infrastructure;

namespace Dashboard.Features.Products;

/// <param name="IsDepartmentTool">
/// True for the dashboard itself. It lives under products/ only to inherit CI (spec 008), and the
/// UI says so rather than presenting it as a fifth product.
/// </param>
public sealed record ProductView(
    string Name,
    string Path,
    bool HasBackend,
    bool HasFrontend,
    bool HasComposeStack,
    bool HasDatabase,
    bool HasRestoreTest,
    bool IsDepartmentTool,
    IReadOnlyList<Spec> Specs);

public sealed record ProductsView(IReadOnlyList<ProductView> Products, IReadOnlyList<Spec> Orphans);

/// <summary>Query: every product on disk with the specs that name it. Reads nothing from GitHub.</summary>
public sealed record ListProducts;

/// <remarks>
/// A query handler, so it cannot write. That is deliberate and load-bearing: spec 008's first
/// requirement is derived state, never stored state, and a type with no write path cannot invent
/// a status.
/// </remarks>
public sealed class ListProductsHandler(RepoFiles files)
{
    public ProductsView Handle(ListProducts _)
    {
        var specs = AllSpecs(files);
        var names = files.ListDirectories("products");

        var products = names.Select(name =>
        {
            var compose = files.Exists($"products/{name}/docker-compose.yml");
            return new ProductView(
                Name: name,
                Path: $"products/{name}",
                HasBackend: files.Exists($"products/{name}/backend"),
                HasFrontend: files.Exists($"products/{name}/frontend"),
                HasComposeStack: compose,
                HasDatabase: compose && HasDbService(files, name),
                HasRestoreTest: HasRestoreTestEntry(files, name),
                IsDepartmentTool: name == "dashboard",
                Specs: specs.Where(s => Owns(name, s)).OrderBy(s => s.Number).ToList());
        }).ToList();

        // A spec whose Product: matches no directory. Shown rather than dropped — silently
        // discarding it is how a typo'd header becomes invisible.
        var orphans = specs
            .Where(s => !names.Any(n => Owns(n, s)))
            .OrderBy(s => s.Number)
            .ToList();

        return new ProductsView(products, orphans);
    }

    internal static bool Owns(string productDirectory, Spec spec) =>
        string.Equals(productDirectory, spec.Product, StringComparison.OrdinalIgnoreCase);

    internal static IReadOnlyList<Spec> AllSpecs(RepoFiles files) =>
        files.ListFiles("docs/specs", "*.md")
            // The template is not a spec. GT-031 excludes it for the same reason.
            .Where(p => !p.Contains("000-template", StringComparison.OrdinalIgnoreCase))
            .Select(p => SpecHeaders.Parse(p, files.ReadLines(p)))
            .OfType<Spec>()
            .OrderBy(s => s.Number)
            .ToList();

    // Two leading spaces is a top-level service in these compose files; GT-027 keys on the same
    // shape. Matching "db:" anywhere would also hit a depends_on entry.
    private static bool HasDbService(RepoFiles files, string name) =>
        files.ReadLines($"products/{name}/docker-compose.yml")
            .Any(l => l.TrimEnd('\r') is "  db:" or "  db:  ");

    private static bool HasRestoreTestEntry(RepoFiles files, string name) =>
        files.ReadLines("scripts/restore-test.sh")
            .Any(l => l.TrimStart().StartsWith($"{name})", StringComparison.Ordinal));
}
