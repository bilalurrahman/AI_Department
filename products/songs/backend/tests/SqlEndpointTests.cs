using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

using Songs.Features.Favourites;
using Songs.Features.SongSearch;

namespace Songs.Tests;

/// <summary>
/// Proves the wired SQL path end to end: a configured connection string selects the SQL store, and
/// the endpoints serve requests through it. The SqlServer provider is swapped for an open Sqlite
/// connection so this runs on CI with no SQL Server, while still going through the real DI and the
/// real per-request scoping — which is what makes the persistence claim meaningful.
/// </summary>
public class SqlEndpointTests : IDisposable
{
    private readonly SqliteConnection _conn;

    public SqlEndpointTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        using var ctx = new SongsDbContext(
            new DbContextOptionsBuilder<SongsDbContext>().UseSqlite(_conn).Options);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    private sealed class SilentSearch : ISongSearch
    {
        public Task<IReadOnlyList<SongResult>> SearchAsync(string term, int limit, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<SongResult>>(Array.Empty<SongResult>());
    }

    private WebApplicationFactory<Program> Factory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            // UseSetting, not ConfigureAppConfiguration: Program reads the connection string while
            // it builds the app, which happens before ConfigureAppConfiguration callbacks are
            // applied. A value added there arrives too late to pick the store, and the test would
            // silently run against the in-memory one. UseSetting lands in the builder's
            // configuration early enough. (The store-type assertion below is what keeps this
            // honest — without it, every test here would pass without touching SQL at all.)
            b.UseSetting("FeatureFlags:Songs", "true");
            // A connection string being present is what selects the SQL store; the value is
            // replaced below, so nothing here points at a real server.
            b.UseSetting("ConnectionStrings:Default", "Server=sql-selected-but-overridden;Database=x;");
            b.ConfigureServices(services =>
            {
                // Replace the SqlServer options registered by Program with the open Sqlite connection.
                services.RemoveAll<DbContextOptions<SongsDbContext>>();
                services.AddDbContext<SongsDbContext>(o => o.UseSqlite(_conn));
                // No network, ever: the provider is never exercised by these tests.
                services.RemoveAll<ISongSearch>();
                services.AddSingleton<ISongSearch>(new SilentSearch());
            });
        });

    private static async Task<JsonElement> BodyOf(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, string trackId, string title) =>
        client.PostAsJsonAsync("/favourites", new
        {
            providerTrackId = trackId,
            title,
            artist = "Queen",
            album = "A Night at the Opera",
            artworkUrl = "https://example.com/a.jpg",
            previewUrl = (string?)null,
        });

    [Fact]
    public void A_configured_connection_string_selects_the_sql_store()
    {
        using var factory = Factory();
        using var scope = factory.Services.CreateScope();

        Assert.IsType<SqlFavouritesStore>(scope.ServiceProvider.GetRequiredService<IFavouritesStore>());
    }

    [Fact]
    public void No_connection_string_keeps_the_in_memory_store()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b => b.UseSetting("FeatureFlags:Songs", "true"));
        using var scope = factory.Services.CreateScope();

        Assert.IsType<InMemoryFavouritesStore>(scope.ServiceProvider.GetRequiredService<IFavouritesStore>());
    }

    [Fact]
    public async Task A_favourite_added_in_one_request_is_there_in_the_next()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Created, (await AddAsync(client, "1", "Bohemian Rhapsody")).StatusCode);

        // A separate request, a separate DI scope, a separate DbContext.
        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(1, favs.GetArrayLength());
        Assert.Equal("Bohemian Rhapsody", favs[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task The_list_outlives_the_application_that_wrote_it()
    {
        // The strongest form of the persistence claim: tear the whole app down and build a new one
        // over the same database. This is what restarting the backend does.
        using (var first = Factory())
        using (var client = first.CreateClient())
        {
            Assert.Equal(HttpStatusCode.Created, (await AddAsync(client, "1", "Survivor")).StatusCode);
        }

        using var second = Factory();
        using var afterRestart = second.CreateClient();

        var favs = (await BodyOf(await afterRestart.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(1, favs.GetArrayLength());
        Assert.Equal("Survivor", favs[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Adding_the_same_track_twice_through_the_api_keeps_one_entry()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        var first = await AddAsync(client, "1", "Bohemian Rhapsody");
        var second = await AddAsync(client, "1", "Bohemian Rhapsody");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode); // no error on re-add
        Assert.Equal(
            (await BodyOf(first)).GetProperty("id").GetInt32(),
            (await BodyOf(second)).GetProperty("id").GetInt32());

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(1, favs.GetArrayLength());
    }

    [Fact]
    public async Task Favourites_come_back_newest_first()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        await AddAsync(client, "1", "first");
        await AddAsync(client, "2", "second");
        await AddAsync(client, "3", "third");

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(
            new[] { "third", "second", "first" },
            favs.EnumerateArray().Select(f => f.GetProperty("title").GetString()).ToArray());
    }

    [Fact]
    public async Task Delete_removes_the_row_then_404s()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var id = (await BodyOf(await AddAsync(client, "1", "T"))).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/favourites/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/favourites/{id}")).StatusCode);

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(0, favs.GetArrayLength());
    }
}
