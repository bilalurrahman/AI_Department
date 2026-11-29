using Songs.Infrastructure;

namespace Songs.Features.SongSearch;

/// <summary>
/// The song-search slice: its services and its endpoint, registered from Program.cs in two lines.
/// Adding a feature means adding a folder like this one — not editing a file this feature shares.
/// </summary>
public static class SongSearchEndpoints
{
    /// <summary>How many results a search returns. Missing/non-positive falls back to the default.</summary>
    private const int DefaultSearchLimit = 25;

    internal static int SearchLimit(IConfiguration config) =>
        int.TryParse(config["Songs:SearchLimit"], out var n) && n > 0 ? n : DefaultSearchLimit;

    /// <summary>
    /// Registers the search provider. iTunes needs no key, so nothing here is a secret. An explicit
    /// timeout keeps a slow provider from hanging a request; tests replace <see cref="ISongSearch"/>
    /// with a fake, so they never call out.
    /// </summary>
    public static IServiceCollection AddSongSearch(this IServiceCollection services, IConfiguration config)
    {
        services.AddHttpClient<ISongSearch, ITunesSongSearch>(client =>
        {
            var baseUrl = config["Songs:ProviderBaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "https://itunes.apple.com/";
            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(5);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AI-Department-Songs/1.0");
        });
        return services;
    }

    /// <summary>Maps <c>GET /songs/search</c>, behind the Songs flag (off =&gt; invisible =&gt; 404).</summary>
    public static IEndpointRouteBuilder MapSongSearch(this IEndpointRouteBuilder app)
    {
        app.MapGet("/songs/search", async (HttpContext ctx, string? q, IFeatureFlags flags, ISongSearch search,
            IConfiguration config, ILoggerFactory loggerFactory) =>
        {
            if (!flags.IsEnabled("Songs"))
                return Results.NotFound();

            if (string.IsNullOrWhiteSpace(q))
                return Http.Json(new { error = "a search term (q) is required" }, StatusCodes.Status400BadRequest);

            try
            {
                var results = await search.SearchAsync(q.Trim(), SearchLimit(config), ctx.RequestAborted);
                return Http.Json(
                    new
                    {
                        results = results.Select(r => new
                        {
                            providerTrackId = r.ProviderTrackId,
                            title = r.Title,
                            artist = r.Artist,
                            album = r.Album,
                            artworkUrl = r.ArtworkUrl,
                            previewUrl = r.PreviewUrl,
                        }),
                    },
                    StatusCodes.Status200OK);
            }
            catch (Exception ex)
            {
                // A provider outage must degrade only search — the stored favourites stay readable,
                // and nothing escapes as an unhandled exception.
                loggerFactory.CreateLogger("Songs.Search").LogWarning(ex, "Song search failed");
                return Http.Json(new { error = "song search is unavailable" }, StatusCodes.Status502BadGateway);
            }
        });

        return app;
    }
}
