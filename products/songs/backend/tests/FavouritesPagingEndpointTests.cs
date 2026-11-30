using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Songs.Features.Favourites;
using Songs.Features.SongSearch;
using Xunit;

namespace Songs.Tests;

/// <summary>
/// The paged <c>GET /favourites</c> contract over HTTP (spec 007): defaults, limits, cursors, and
/// the rejections. Runs against the in-memory store, so no database and no network.
/// </summary>
public class FavouritesPagingEndpointTests
{
    private sealed class NoSearch : ISongSearch
    {
        public Task<IReadOnlyList<SongResult>> SearchAsync(string term, int limit, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<SongResult>>(Array.Empty<SongResult>());
    }

    private static WebApplicationFactory<Program> Factory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("FeatureFlags:Songs", "true");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<ISongSearch>();
                s.AddSingleton<ISongSearch>(new NoSearch());
            });
        });

    private static async Task<JsonElement> BodyOf(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

    private static async Task SeedAsync(HttpClient client, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            var res = await client.PostAsJsonAsync("/favourites", new
            {
                providerTrackId = $"{i}",
                title = $"song {i}",
                artist = "Artist",
                album = "Album",
            });
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        }
    }

    private static string[] Titles(JsonElement body) =>
        body.GetProperty("favourites").EnumerateArray()
            .Select(f => f.GetProperty("title").GetString()!).ToArray();

    private static string? NextCursor(JsonElement body) =>
        body.GetProperty("nextCursor").ValueKind == JsonValueKind.Null
            ? null
            : body.GetProperty("nextCursor").GetString();

    [Fact]
    public async Task Defaults_to_twenty_five_and_offers_a_cursor()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SeedAsync(client, 30);

        var body = await BodyOf(await client.GetAsync("/favourites"));

        Assert.Equal(25, body.GetProperty("favourites").GetArrayLength());
        Assert.NotNull(NextCursor(body));
        Assert.Equal("song 30", Titles(body)[0]); // newest first
    }

    [Fact]
    public async Task Following_the_cursor_walks_the_whole_list_exactly_once()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SeedAsync(client, 30);

        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = cursor is null ? "/favourites?pageSize=10" : $"/favourites?pageSize=10&cursor={Uri.EscapeDataString(cursor)}";
            var body = await BodyOf(await client.GetAsync(url));
            seen.AddRange(Titles(body));
            cursor = NextCursor(body);
            pages++;
            Assert.True(pages <= 5, "paging did not terminate");
        } while (cursor is not null);

        Assert.Equal(3, pages);
        Assert.Equal(30, seen.Count);
        Assert.Equal(30, seen.Distinct().Count()); // no row served twice
        Assert.Equal("song 30", seen[0]);
        Assert.Equal("song 1", seen[^1]);
    }

    [Fact]
    public async Task The_last_page_reports_no_next_cursor()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SeedAsync(client, 5);

        var body = await BodyOf(await client.GetAsync("/favourites?pageSize=25"));

        Assert.Equal(5, body.GetProperty("favourites").GetArrayLength());
        Assert.Null(NextCursor(body));
    }

    [Fact]
    public async Task An_exactly_full_page_does_not_promise_a_page_that_is_not_there()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SeedAsync(client, 10);

        // Exactly pageSize rows: fetching pageSize+1 finds no extra, so there must be no cursor.
        var body = await BodyOf(await client.GetAsync("/favourites?pageSize=10"));

        Assert.Equal(10, body.GetProperty("favourites").GetArrayLength());
        Assert.Null(NextCursor(body));
    }

    [Fact]
    public async Task An_empty_list_pages_cleanly()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        var body = await BodyOf(await client.GetAsync("/favourites"));

        Assert.Equal(0, body.GetProperty("favourites").GetArrayLength());
        Assert.Null(NextCursor(body));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("101")]
    [InlineData("abc")]
    [InlineData("2.5")]
    [InlineData("")]
    public async Task A_bad_page_size_is_rejected_rather_than_clamped(string pageSize)
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        var res = await client.GetAsync($"/favourites?pageSize={Uri.EscapeDataString(pageSize)}");

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task The_maximum_page_size_is_allowed()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/favourites?pageSize=100")).StatusCode);
    }

    [Theory]
    [InlineData("nonsense!!")]
    [InlineData("MA==")]  // decodes to "0"
    [InlineData("LTU=")]  // decodes to "-5"
    [InlineData("YWJj")]  // decodes to "abc"
    public async Task A_bad_cursor_is_a_400_not_a_500(string cursor)
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SeedAsync(client, 3);

        var res = await client.GetAsync($"/favourites?cursor={Uri.EscapeDataString(cursor)}");

        // Client-supplied input: it must be refused, never thrown on.
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Paging_is_still_invisible_when_the_flag_is_off()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b => b.UseSetting("FeatureFlags:Songs", "false"));
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/favourites?pageSize=10")).StatusCode);
    }
}
