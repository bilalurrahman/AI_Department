namespace Dashboard.Features.Drafts;

public enum DraftKind
{
    Feature,
    Bug,
    Chore,
}

/// <summary>
/// A request the owner has written down but not yet put on GitHub.
/// </summary>
/// <param name="IssueNumber">
/// Null while this is a draft. Once set, <b>GitHub is authoritative</b> and the title and body
/// here are only a record of what was sent (spec 008). A local row is therefore either a draft or
/// a pointer, never a competing copy — which is how two sources of truth are avoided rather than
/// synchronised.
/// </param>
public sealed record Draft(
    long Id,
    string Title,
    string Body,
    string Product,
    DraftKind Kind,
    DateTimeOffset CreatedAt,
    int? IssueNumber,
    DateTimeOffset? PromotedAt)
{
    public bool Promoted => IssueNumber is not null;
}

/// <summary>What the owner typed. Validated before it reaches the store.</summary>
public sealed record NewDraft(string? Title, string? Body, string? Product, string? Kind);

public static class DraftValidation
{
    public const int MaxTitle = 200;
    public const int MaxBody = 20_000;

    /// <summary>
    /// Returns the validated draft, or the reason it was rejected.
    /// </summary>
    /// <remarks>
    /// Length limits exist because this text becomes a GitHub issue; `gh` would reject an
    /// over-long title after the draft had already been stored, which is a confusing place to
    /// find out. Nothing here strips or escapes characters: the title is stored and sent verbatim,
    /// and <c>GhCli</c>'s argv boundary is what makes that safe. Sanitising here instead would
    /// silently alter what the owner wrote and still leave the boundary untested.
    /// </remarks>
    public static (NewDraftValid? Valid, string? Error) Check(NewDraft input, IReadOnlyList<string> products)
    {
        var title = (input.Title ?? "").Trim();
        if (title.Length == 0) return (null, "a title is required");
        if (title.Length > MaxTitle) return (null, $"the title must be {MaxTitle} characters or fewer");

        var body = input.Body ?? "";
        if (body.Length > MaxBody) return (null, $"the body must be {MaxBody} characters or fewer");

        // A newline in a GitHub issue title is silently dropped by the API, so the stored draft
        // would stop matching the issue it created.
        if (title.Contains('\n') || title.Contains('\r')) return (null, "the title must be one line");

        if (!Enum.TryParse<DraftKind>(input.Kind ?? "", ignoreCase: true, out var kind))
        {
            return (null, "kind must be feature, bug or chore");
        }

        var product = (input.Product ?? "").Trim();
        if (product.Length == 0) return (null, "a product is required");
        // Checked against the products on disk, not a free string: a typo'd product would make the
        // item invisible in every product view.
        var match = products.FirstOrDefault(p => string.Equals(p, product, StringComparison.OrdinalIgnoreCase));
        if (match is null) return (null, $"'{product}' is not a product in this repository");

        return (new NewDraftValid(title, body, match, kind), null);
    }
}

/// <summary>A draft that has passed validation. Only the store accepts this type.</summary>
public sealed record NewDraftValid(string Title, string Body, string Product, DraftKind Kind);
