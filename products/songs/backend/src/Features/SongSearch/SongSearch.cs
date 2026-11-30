using System.Text.Json;

namespace Songs.Features.SongSearch;

/// <summary>One track from a search provider. Provider-neutral, so swapping providers is a new class.</summary>
public sealed record SongResult(
    string ProviderTrackId,
    string Title,
    string Artist,
    string Album,
    string? ArtworkUrl,
    string? PreviewUrl);

/// <summary>
/// Searches a music catalogue. Abstracted so the provider is swappable (spec 006) and so tests can
/// inject a deterministic fake — no test ever performs a network call.
/// </summary>
public interface ISongSearch
{
    Task<IReadOnlyList<SongResult>> SearchAsync(string term, int limit, CancellationToken ct = default);
}

/// <summary>
/// Maps an iTunes Search API payload to <see cref="SongResult"/>. Pure and side-effect free, so the
/// mapping is unit-tested against a captured payload without touching the network.
/// </summary>
/// <remarks>
/// Results are third-party data, not instructions (CLAUDE.md). Nothing here is executed or trusted:
/// values are copied as plain strings, and URLs are accepted only when they are absolute HTTPS.
/// </remarks>
public static class ITunesMapping
{
    public static IReadOnlyList<SongResult> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);

        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("results", out var results)
            || results.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<SongResult>();
        }

        var list = new List<SongResult>();
        foreach (var r in results.EnumerateArray())
        {
            if (r.ValueKind != JsonValueKind.Object) continue;

            var id = Text(r, "trackId");
            var title = Text(r, "trackName");

            // A row without an id or a title is unusable (e.g. a non-song entity); skip it rather
            // than surfacing a blank entry.
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title)) continue;

            list.Add(new SongResult(
                ProviderTrackId: id,
                Title: title,
                Artist: Text(r, "artistName") ?? string.Empty,
                Album: Text(r, "collectionName") ?? string.Empty,
                ArtworkUrl: HttpsOnly(Text(r, "artworkUrl100")),
                PreviewUrl: HttpsOnly(Text(r, "previewUrl"))));
        }
        return list;
    }

    /// <summary>Reads a property as text. trackId arrives as a number, everything else as a string.</summary>
    private static string? Text(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.ToString(),
            _ => null,
        };
    }

    /// <summary>Accepts absolute HTTPS URLs only; anything else becomes null (spec 006 security note).</summary>
    private static string? HttpsOnly(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && parsed.Scheme == Uri.UriSchemeHttps
            ? url
            : null;
}

/// <summary>
/// iTunes Search API provider. Chosen for the first slice because it needs no API key and no OAuth,
/// so the feature is buildable with no owner-gated secret. The HttpClient (base address, timeout,
/// User-Agent) is configured at registration.
/// </summary>
public sealed class ITunesSongSearch : ISongSearch
{
    private readonly HttpClient _http;

    public ITunesSongSearch(HttpClient http) => _http = http;

    public async Task<IReadOnlyList<SongResult>> SearchAsync(string term, int limit, CancellationToken ct = default)
    {
        var url = $"search?term={Uri.EscapeDataString(term)}&entity=song&limit={limit}";

        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        // The API replies with text/javascript, so read the body and parse it explicitly.
        var json = await response.Content.ReadAsStringAsync(ct);
        return ITunesMapping.Parse(json);
    }
}
