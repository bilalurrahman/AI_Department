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
                req.ArtworkUrl,
                req.PreviewUrl);

            return Http.Json(Shape(store.Add(song)), StatusCodes.Status201Created);
        });

        // List favourites, newest first.
        app.MapGet("/favourites", (IFeatureFlags flags, IFavouritesStore store) =>
        {
            if (!flags.IsEnabled("Songs"))
                return Results.NotFound();

            return Http.Json(new { favourites = store.All().Select(Shape) }, StatusCodes.Status200OK);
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
