using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

using Songs.Features.Favourites;
using Songs.Features.SongSearch;

namespace Songs.Tests;

/// <summary>
/// End-to-end endpoint behaviour with a deterministic fake provider injected, so no test performs a
/// network call. Covers the spec-006 acceptance criteria.
/// </summary>
public class SongsEndpointTests
{
    /// <summary>Deterministic stand-in for <see cref="ISongSearch"/>. Can also simulate an outage.</summary>
    private sealed class FakeSongSearch : ISongSearch
    {
        public List<SongResult> Results { get; } = new();
        public Exception? ThrowOnSearch { get; set; }
        public int Calls { get; private set; }
        public int? LastLimit { get; private set; }

        public Task<IReadOnlyList<SongResult>> SearchAsync(string term, int limit, CancellationToken ct = default)
        {
            Calls++;
            LastLimit = limit;
            if (ThrowOnSearch is not null) throw ThrowOnSearch;
            return Task.FromResult<IReadOnlyList<SongResult>>(Results);
        }
    }

    private static SongResult Song(string id, string title) =>
        new(id, title, "Queen", "A Night at the Opera", "https://example.com/a.jpg", "https://example.com/p.m4a");

    private static WebApplicationFactory<Program> Factory(FakeSongSearch fake, bool enabled = true, int? limit = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, cfg) =>
            {
                var dict = new Dictionary<string, string?> { ["FeatureFlags:Songs"] = enabled ? "true" : "false" };
                if (limit is int n) dict["Songs:SearchLimit"] = n.ToString();
                cfg.AddInMemoryCollection(dict);
            });
            b.ConfigureServices(services =>
            {
                services.RemoveAll<ISongSearch>();
                services.AddSingleton<ISongSearch>(fake);
            });
        });

    private static async Task<JsonElement> BodyOf(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, SongResult s) =>
        client.PostAsJsonAsync("/favourites", new
        {
            providerTrackId = s.ProviderTrackId,
            title = s.Title,
            artist = s.Artist,
            album = s.Album,
            artworkUrl = s.ArtworkUrl,
            previewUrl = s.PreviewUrl,
        });

    // --- search ---------------------------------------------------------------------------------

    [Fact]
    public async Task Search_returns_provider_results()
    {
        var fake = new FakeSongSearch();
        fake.Results.Add(Song("1", "Bohemian Rhapsody"));
        fake.Results.Add(Song("2", "Under Pressure"));
        using var client = Factory(fake).CreateClient();

        var res = await client.GetAsync("/songs/search?q=queen");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var results = (await BodyOf(res)).GetProperty("results");
        Assert.Equal(2, results.GetArrayLength());
        Assert.Equal("Bohemian Rhapsody", results[0].GetProperty("title").GetString());
        Assert.Equal("Queen", results[0].GetProperty("artist").GetString());
    }

    [Theory]
    [InlineData("/songs/search")]
    [InlineData("/songs/search?q=")]
    [InlineData("/songs/search?q=%20%20")]
    public async Task Blank_search_term_is_rejected_without_calling_the_provider(string url)
    {
        var fake = new FakeSongSearch();
        using var client = Factory(fake).CreateClient();

        var res = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(0, fake.Calls); // provider never touched
    }

    [Fact]
    public async Task Search_uses_the_configured_limit()
    {
        var fake = new FakeSongSearch();
        using var client = Factory(fake, limit: 3).CreateClient();

        await client.GetAsync("/songs/search?q=queen");

        Assert.Equal(3, fake.LastLimit);
    }

    [Fact]
    public async Task Search_defaults_the_limit_to_25()
    {
        var fake = new FakeSongSearch();
        using var client = Factory(fake).CreateClient();

        await client.GetAsync("/songs/search?q=queen");

        Assert.Equal(25, fake.LastLimit);
    }

    [Fact]
    public async Task Provider_failure_degrades_search_only_and_favourites_still_work()
    {
        var fake = new FakeSongSearch { ThrowOnSearch = new HttpRequestException("provider down") };
        using var client = Factory(fake).CreateClient();

        // A favourite stored before the outage.
        Assert.Equal(HttpStatusCode.Created, (await AddAsync(client, Song("1", "Keeper"))).StatusCode);

        var search = await client.GetAsync("/songs/search?q=queen");
        Assert.Equal(HttpStatusCode.BadGateway, search.StatusCode); // clear error, nothing unhandled

        // The stored data must stay readable through a provider outage.
        var favs = await client.GetAsync("/favourites");
        Assert.Equal(HttpStatusCode.OK, favs.StatusCode);
        Assert.Equal(1, (await BodyOf(favs)).GetProperty("favourites").GetArrayLength());
    }

    // --- favourites -----------------------------------------------------------------------------

    [Fact]
    public async Task Add_then_list_returns_the_favourite()
    {
        using var client = Factory(new FakeSongSearch()).CreateClient();

        var added = await AddAsync(client, Song("1", "Bohemian Rhapsody"));
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(1, favs.GetArrayLength());
        Assert.Equal("Bohemian Rhapsody", favs[0].GetProperty("title").GetString());
        Assert.Equal("1", favs[0].GetProperty("providerTrackId").GetString());
    }

    [Fact]
    public async Task Adding_the_same_track_twice_keeps_exactly_one_entry()
    {
        using var client = Factory(new FakeSongSearch()).CreateClient();

        var first = await AddAsync(client, Song("1", "Bohemian Rhapsody"));
        var second = await AddAsync(client, Song("1", "Bohemian Rhapsody"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode); // no error on re-add
        Assert.Equal(
            (await BodyOf(first)).GetProperty("id").GetInt32(),
            (await BodyOf(second)).GetProperty("id").GetInt32());

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(1, favs.GetArrayLength());
    }

    [Fact]
    public async Task Favourites_are_listed_newest_first()
    {
        using var client = Factory(new FakeSongSearch()).CreateClient();

        await AddAsync(client, Song("1", "first"));
        await AddAsync(client, Song("2", "second"));
        await AddAsync(client, Song("3", "third"));

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(
            new[] { "third", "second", "first" },
            favs.EnumerateArray().Select(f => f.GetProperty("title").GetString()).ToArray());
    }

    [Theory]
    [InlineData("""{ "title": "no track id" }""")]
    [InlineData("""{ "providerTrackId": "1" }""")]
    [InlineData("""{ "providerTrackId": "  ", "title": "  " }""")]
    public async Task Add_requires_a_track_id_and_title(string body)
    {
        using var client = Factory(new FakeSongSearch()).CreateClient();

        var res = await client.PostAsync("/favourites",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Delete_removes_the_favourite_then_404s()
    {
        using var client = Factory(new FakeSongSearch()).CreateClient();
        var id = (await BodyOf(await AddAsync(client, Song("1", "T")))).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/favourites/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/favourites/{id}")).StatusCode);

        var favs = (await BodyOf(await client.GetAsync("/favourites"))).GetProperty("favourites");
        Assert.Equal(0, favs.GetArrayLength());
    }

    // --- flag + health --------------------------------------------------------------------------

    [Fact]
    public async Task Everything_is_404_when_the_flag_is_off()
    {
        using var client = Factory(new FakeSongSearch(), enabled: false).CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/songs/search?q=queen")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/favourites")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/favourites/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await AddAsync(client, Song("1", "T"))).StatusCode);
    }

    [Fact]
    public async Task Health_is_available_regardless_of_the_flag()
    {
        using var client = Factory(new FakeSongSearch(), enabled: false).CreateClient();

        var res = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("ok", (await BodyOf(res)).GetProperty("status").GetString());
    }
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("http://example.com/a.jpg")]
    [InlineData("//example.com/a.jpg")]
    [InlineData("  ")]
    public async Task Adding_a_favourite_strips_a_url_that_is_not_absolute_https(string hostile)
    {
        // The client is as untrusted as the provider. Search results have always been filtered;
        // this path had not been, so a favourite could be stored carrying a scheme that executes
        // when the browser renders it as an img src.
        using var client = Factory(new FakeSongSearch()).CreateClient();

        var posted = await client.PostAsJsonAsync("/favourites", new
        {
            providerTrackId = "hostile-1",
            title = "T",
            artist = "A",
            album = "B",
            artworkUrl = hostile,
            previewUrl = hostile,
        });

        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        var created = await posted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, created.GetProperty("artworkUrl").ValueKind);

        // And it is not merely absent from the response — it was never stored.
        var listed = await client.GetFromJsonAsync<JsonElement>("/favourites");
        var row = listed.GetProperty("favourites").EnumerateArray()
            .Single(f => f.GetProperty("providerTrackId").GetString() == "hostile-1");
        Assert.Equal(JsonValueKind.Null, row.GetProperty("artworkUrl").ValueKind);
    }

    [Fact]
    public async Task Adding_a_favourite_keeps_an_absolute_https_url()
    {
        using var client = Factory(new FakeSongSearch()).CreateClient();

        var posted = await client.PostAsJsonAsync("/favourites", new
        {
            providerTrackId = "ok-1",
            title = "T",
            artist = "A",
            album = "B",
            artworkUrl = "https://example.com/a.jpg",
        });

        var created = await posted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("https://example.com/a.jpg", created.GetProperty("artworkUrl").GetString());
    }

}
