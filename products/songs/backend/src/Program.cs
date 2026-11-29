using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Songs;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Structured logging (observability.md). Console sink in dev; add Azure Monitor sink in cloud.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter()));

builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();

// Store selection: SQL Server when a connection string is configured, else in-memory (local dev
// and tests). Schema is owned by db/migrations — the app never creates it. Same split as Waitlist,
// so no environment is implicitly upgraded by this slice.
var connectionString = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<SongsDbContext>(o => o.UseSqlServer(connectionString));
    builder.Services.AddScoped<IFavouritesStore, SqlFavouritesStore>();
}
else
{
    builder.Services.AddSingleton<IFavouritesStore, InMemoryFavouritesStore>();
}

// Search provider. iTunes needs no key, so nothing here is a secret. An explicit timeout keeps a
// slow provider from hanging a request; tests replace ISongSearch with a fake, so they never call out.
builder.Services.AddHttpClient<ISongSearch, ITunesSongSearch>(client =>
{
    var baseUrl = builder.Configuration["Songs:ProviderBaseUrl"];
    if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "https://itunes.apple.com/";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("AI-Department-Songs/1.0");
});

var app = builder.Build();

// Liveness/readiness — used by the CD smoke test. String body keeps it runtime-robust under the
// in-memory TestServer (Results.Ok(object) needs PipeWriter.UnflushedBytes, absent on some runtimes).
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

static IResult Json(object value, int status) =>
    Results.Content(JsonSerializer.Serialize(value), "application/json", statusCode: status);

// How many results a search returns. Missing/non-positive falls back to the default (spec 006).
static int SearchLimit(IConfiguration config)
{
    const int defaultLimit = 25;
    return int.TryParse(config["Songs:SearchLimit"], out var n) && n > 0 ? n : defaultLimit;
}

static object Shape(Favourite f) => new
{
    id = f.Id,
    providerTrackId = f.ProviderTrackId,
    title = f.Title,
    artist = f.Artist,
    album = f.Album,
    artworkUrl = f.ArtworkUrl,
    addedAt = f.AddedAt,
};

// Search the provider — behind the Songs flag (off => feature invisible => 404).
app.MapGet("/songs/search", async (HttpContext ctx, string? q, IFeatureFlags flags, ISongSearch search,
    IConfiguration config, ILoggerFactory loggerFactory) =>
{
    if (!flags.IsEnabled("Songs"))
        return Results.NotFound();

    if (string.IsNullOrWhiteSpace(q))
        return Json(new { error = "a search term (q) is required" }, StatusCodes.Status400BadRequest);

    try
    {
        var results = await search.SearchAsync(q.Trim(), SearchLimit(config), ctx.RequestAborted);
        return Json(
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
        // A provider outage must degrade only search — the stored favourites stay readable, and
        // nothing escapes as an unhandled exception.
        loggerFactory.CreateLogger("Songs.Search").LogWarning(ex, "Song search failed");
        return Json(new { error = "song search is unavailable" }, StatusCodes.Status502BadGateway);
    }
});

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
        return Json(new { error = "a JSON body is required" }, StatusCodes.Status400BadRequest);
    }

    if (req is null || string.IsNullOrWhiteSpace(req.ProviderTrackId) || string.IsNullOrWhiteSpace(req.Title))
        return Json(new { error = "providerTrackId and title are required" }, StatusCodes.Status400BadRequest);

    var song = new SongResult(
        req.ProviderTrackId!.Trim(),
        req.Title!.Trim(),
        req.Artist?.Trim() ?? string.Empty,
        req.Album?.Trim() ?? string.Empty,
        req.ArtworkUrl,
        req.PreviewUrl);

    return Json(Shape(store.Add(song)), StatusCodes.Status201Created);
});

// List favourites, newest first.
app.MapGet("/favourites", (IFeatureFlags flags, IFavouritesStore store) =>
{
    if (!flags.IsEnabled("Songs"))
        return Results.NotFound();

    return Json(new { favourites = store.All().Select(Shape) }, StatusCodes.Status200OK);
});

// Remove a favourite.
app.MapDelete("/favourites/{id:int}", (int id, IFeatureFlags flags, IFavouritesStore store) =>
{
    if (!flags.IsEnabled("Songs"))
        return Results.NotFound();

    return store.Remove(id) ? Results.NoContent() : Results.NotFound();
});

app.Run();

public sealed record AddFavouriteRequest(
    string? ProviderTrackId,
    string? Title,
    string? Artist,
    string? Album,
    string? ArtworkUrl,
    string? PreviewUrl);

public partial class Program; // for WebApplicationFactory in tests
