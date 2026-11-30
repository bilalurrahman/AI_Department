using Xunit;

using Songs.Features.Favourites;
using Songs.Features.SongSearch;

namespace Songs.Tests;

/// <summary>
/// Mapping of the iTunes Search payload, tested against captured JSON — never the live API, so these
/// pass offline and cannot be broken by rate limits (spec 006).
/// </summary>
public class ITunesMappingTests
{
    // Trimmed to the fields the mapping reads, in the shape the real API returns them
    // (trackId is a number, everything else a string).
    private const string SamplePayload = """
    {
      "resultCount": 2,
      "results": [
        {
          "trackId": 1440806041,
          "trackName": "Bohemian Rhapsody",
          "artistName": "Queen",
          "collectionName": "A Night at the Opera",
          "artworkUrl100": "https://example.com/art100.jpg",
          "previewUrl": "https://example.com/preview.m4a"
        },
        {
          "trackId": 42,
          "trackName": "Another One Bites the Dust",
          "artistName": "Queen",
          "collectionName": "The Game"
        }
      ]
    }
    """;

    [Fact]
    public void Maps_all_fields_from_a_full_row()
    {
        var results = ITunesMapping.Parse(SamplePayload);

        Assert.Equal(2, results.Count);
        var first = results[0];
        Assert.Equal("1440806041", first.ProviderTrackId); // number coerced to text
        Assert.Equal("Bohemian Rhapsody", first.Title);
        Assert.Equal("Queen", first.Artist);
        Assert.Equal("A Night at the Opera", first.Album);
        Assert.Equal("https://example.com/art100.jpg", first.ArtworkUrl);
        Assert.Equal("https://example.com/preview.m4a", first.PreviewUrl);
    }

    [Fact]
    public void Missing_artwork_and_preview_become_null_without_failing()
    {
        var second = ITunesMapping.Parse(SamplePayload)[1];

        Assert.Equal("42", second.ProviderTrackId);
        Assert.Equal("The Game", second.Album);
        Assert.Null(second.ArtworkUrl);
        Assert.Null(second.PreviewUrl);
    }

    [Theory]
    [InlineData("http://example.com/art.jpg")]      // plain http
    [InlineData("javascript:alert(1)")]              // hostile scheme
    [InlineData("//example.com/art.jpg")]            // protocol-relative
    [InlineData("not a url")]
    public void Non_https_urls_are_dropped(string artwork)
    {
        var json = $$"""
        { "results": [ { "trackId": 1, "trackName": "T", "artworkUrl100": "{{artwork}}" } ] }
        """;

        Assert.Null(ITunesMapping.Parse(json)[0].ArtworkUrl);
    }

    [Fact]
    public void Rows_without_an_id_or_title_are_skipped()
    {
        const string json = """
        {
          "results": [
            { "trackName": "No id here" },
            { "trackId": 7 },
            { "trackId": 8, "trackName": "Keeper" }
          ]
        }
        """;

        var results = ITunesMapping.Parse(json);
        Assert.Single(results);
        Assert.Equal("8", results[0].ProviderTrackId);
    }

    [Theory]
    [InlineData("""{ "resultCount": 0, "results": [] }""")]
    [InlineData("""{ "results": "not an array" }""")]
    [InlineData("""{ }""")]
    [InlineData("""[]""")]
    public void Empty_or_unexpected_payloads_yield_no_results(string json)
        => Assert.Empty(ITunesMapping.Parse(json));

    [Fact]
    public void Artist_and_album_default_to_empty_rather_than_null()
    {
        const string json = """{ "results": [ { "trackId": 1, "trackName": "T" } ] }""";

        var only = ITunesMapping.Parse(json)[0];
        Assert.Equal(string.Empty, only.Artist);
        Assert.Equal(string.Empty, only.Album);
    }
}
