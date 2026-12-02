using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Songs.Features.SongSearch;
using Songs.Infrastructure;

namespace Songs.Features.Favourites;

/// <summary>Body of <c>POST /favourites</c>. Every field is third-party text and may be absent.</summary>
public sealed record AddFavouriteRequest(
    string? ProviderTrackId,
    string? Title,
    string? Artist,
    string? Album,
    string? ArtworkUrl,
    string? PreviewUrl);

/// <summary>
/// The favourites slice: its store, its endpoints, and the shape it serves them in.
/// </summary>
public static class FavouritesEndpoints
{
    /// <summary>Page size when the client does not ask for one.</summary>
    internal const int DefaultPageSize = 25;

    /// <summary>Upper bound, so one request cannot ask for the whole table.</summary>
    internal const int MaxPageSize = 100;

    /// <summary>
    /// Selects the store: SQL Server when a connection string is configured, else in-memory (local
    /// dev and tests). Schema is owned by db/migrations — the app never creates it.
    /// </summary>
    public static IServiceCollection AddFavourites(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Default");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<SongsDbContext>(o => o.UseSqlServer(connectionString));
            services.AddScoped<IFavouritesStore, SqlFavouritesStore>();
        }
        else
        {
            services.AddSingleton<IFavouritesStore, InMemoryFavouritesStore>();
        }
        return services;
    }

    private static object Shape(Favourite f) => new
    {
        id = f.Id,
        providerTrackId = f.ProviderTrackId,
        title = f.Title,
        artist = f.Artist,
        album = f.Album,
        artworkUrl = f.ArtworkUrl,
        addedAt = f.AddedAt,
    };

    /// <summary>Maps the favourites endpoints, all behind the Songs flag.</summary>
    public static IEndpointRouteBuilder MapFavourites(this IEndpointRouteBuilder app)
    {
        // Add a favourite. Idempotent per provider track id.
        app.MapPost("/favourites", async (HttpContext ctx, IFeatureFlags flags, IFavouritesStore store) =>
        {
            if (!flags.IsEnabled("Songs"))
                return Results.NotFound();

            AddFavouriteRequest? req;
            try
            {
                req = await ctx.Request.ReadFromJsonAsync<AddFavouriteRequest>();
            }
            catch (JsonException)
            {
                return Http.Json(new { error = "a JSON body is required" }, StatusCodes.Status400BadRequest);
            }

            if (req is null || string.IsNullOrWhiteSpace(req.ProviderTrackId) || string.IsNullOrWhiteSpace(req.Title))
                return Http.Json(new { error = "providerTrackId and title are required" }, StatusCodes.Status400BadRequest);

            var song = new SongResult(
                req.ProviderTrackId!.Trim(),
                req.Title!.Trim(),
                req.Artist?.Trim() ?? string.Empty,
                req.Album?.Trim() ?? string.Empty,
                // A client's URLs are untrusted exactly like a provider's. The search path has
                // always filtered these; this path never did, so a favourite could be stored with
                // `javascript:` in it and served back. The frontend filters again on render, but
                // the API is the trust boundary for what gets persisted.
                UntrustedUrl.HttpsOnly(req.ArtworkUrl),
                UntrustedUrl.HttpsOnly(req.PreviewUrl));

            return Http.Json(Shape(store.Add(song)), StatusCodes.Status201Created);
        });

        // List favourites, newest first, one page at a time (spec 007).
        app.MapGet("/favourites", (IFeatureFlags flags, IFavouritesStore store, string? cursor, string? pageSize) =>
        {
            if (!flags.IsEnabled("Songs"))
                return Results.NotFound();

            // A bad page size is rejected, not silently clamped: quietly returning a different
            // amount than asked for hides the client's bug. Absent is fine and takes the default.
            var size = DefaultPageSize;
            if (pageSize is not null)
            {
                if (!int.TryParse(pageSize, out size) || size < 1 || size > MaxPageSize)
                    return Http.Json(
                        new { error = $"pageSize must be a whole number between 1 and {MaxPageSize}" },
                        StatusCodes.Status400BadRequest);
            }

            int? afterId = null;
            if (cursor is not null)
            {
                if (!Cursor.TryDecode(cursor, out var decoded))
                    return Http.Json(new { error = "cursor is not valid" }, StatusCodes.Status400BadRequest);
                afterId = decoded;
            }

            // Ask for one more than the page: if it arrives there is another page, and the extra
            // row is dropped. One query answers both "what is on this page" and "is there more".
            var rows = store.Page(size + 1, afterId);
            var hasMore = rows.Count > size;
            var page = hasMore ? rows.Take(size).ToList() : rows;

            return Http.Json(
                new
                {
                    favourites = page.Select(Shape),
                    // Null on the last page, so the client stops without a trailing empty request.
                    nextCursor = hasMore && page.Count > 0 ? Cursor.Encode(page[^1].Id) : null,
                },
                StatusCodes.Status200OK);
        });

        // Remove a favourite.
        app.MapDelete("/favourites/{id:int}", (int id, IFeatureFlags flags, IFavouritesStore store) =>
        {
            if (!flags.IsEnabled("Songs"))
                return Results.NotFound();

            return store.Remove(id) ? Results.NoContent() : Results.NotFound();
        });

        return app;
    }
}
