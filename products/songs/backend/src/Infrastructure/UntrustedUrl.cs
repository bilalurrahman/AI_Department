namespace Songs.Infrastructure;

/// <summary>
/// Filtering for URLs that came from outside this process — a search provider's response, or a
/// client's request body. Both are untrusted (products/songs/CLAUDE.md), and both end up in an
/// <c>img src</c> in the browser.
///
/// This lives in Infrastructure rather than in either slice because two slices need it: SongSearch
/// filters what the provider returns, and Favourites filters what a client sends. Putting it in one
/// slice and referencing it from the other would be a second cross-slice dependency, which the
/// product's rules keep to a deliberate minimum.
/// </summary>
public static class UntrustedUrl
{
    /// <summary>
    /// Returns the URL only if it is an absolute HTTPS URL; anything else becomes null. That
    /// rejects <c>javascript:</c>, <c>data:</c>, <c>http:</c> and protocol-relative values, so a
    /// stored favourite cannot carry a scheme that executes when rendered.
    /// </summary>
    public static string? HttpsOnly(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && parsed.Scheme == Uri.UriSchemeHttps
            ? url
            : null;
}
