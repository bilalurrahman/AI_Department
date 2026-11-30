using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

using Songs.Features.Favourites;
using Songs.Features.SongSearch;

namespace Songs.Tests;

/// <summary>
/// Verifies <see cref="SqlFavouritesStore"/> against a real relational DB (Sqlite in-memory). Each
/// <c>Store()</c> call gets a fresh context over the same connection, mirroring a scoped store per
/// HTTP request — so these also prove the data survives the request that wrote it, which is the
/// whole point of this slice.
/// </summary>
public class SqlFavouritesStoreTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<SongsDbContext> _options;

    public SqlFavouritesStoreTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _options = new DbContextOptionsBuilder<SongsDbContext>().UseSqlite(_conn).Options;
        using var ctx = new SongsDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    private SqlFavouritesStore Store() => new(new SongsDbContext(_options));

    private static SongResult Song(string id, string title = "T") =>
        new(id, title, "Queen", "A Night at the Opera", "https://example.com/a.jpg", "https://example.com/p.m4a");

    [Fact]
    public void Add_persists_the_song_and_returns_it_with_an_id()
    {
        var saved = Store().Add(Song("1", "Bohemian Rhapsody"));

        Assert.True(saved.Id > 0);
        Assert.Equal("1", saved.ProviderTrackId);
        Assert.Equal("Bohemian Rhapsody", saved.Title);
        Assert.Equal("Queen", saved.Artist);
        Assert.Equal("https://example.com/a.jpg", saved.ArtworkUrl);
    }

    [Fact]
    public void A_favourite_survives_the_context_that_wrote_it()
    {
        Store().Add(Song("1", "Bohemian Rhapsody"));

        // A different context over the same database — the request that added it is long gone.
        var all = Store().Page(100);

        Assert.Single(all);
        Assert.Equal("Bohemian Rhapsody", all[0].Title);
    }

    [Fact]
    public void Adding_the_same_track_twice_is_idempotent()
    {
        var first = Store().Add(Song("1"));
        var again = Store().Add(Song("1"));

        Assert.Equal(first.Id, again.Id);
        Assert.Single(Store().Page(100));
    }

    [Fact]
    public void A_re_add_returns_the_stored_row_not_the_newly_supplied_metadata()
    {
        var first = Store().Add(Song("1", "Original title"));

        // Same track, different title: the stored entry wins, and nothing is duplicated.
        var again = Store().Add(Song("1", "Different title"));

        Assert.Equal(first.Id, again.Id);
        Assert.Equal("Original title", again.Title);
        Assert.Single(Store().Page(100));
    }

    [Fact]
    public void The_unique_index_is_what_actually_prevents_duplicates()
    {
        Store().Add(Song("1"));

        // Bypass the store's read-before-insert the way a lost race does, and go straight at the
        // database. The index must reject it — that is the guarantee the store leans on (ADR 0006).
        using var ctx = new SongsDbContext(_options);
        ctx.Favourites.Add(new FavouriteRow
        {
            ProviderTrackId = "1",
            Title = "Sneaky duplicate",
            Artist = "X",
            Album = "Y",
            AddedAt = DateTimeOffset.UtcNow,
        });

        Assert.Throws<DbUpdateException>(() => ctx.SaveChanges());
    }

    [Fact]
    public void Add_recovers_when_another_writer_won_the_race()
    {
        // Simulate the race the store is built to survive: the row appears between the store's read
        // and its insert. Writing it directly from another context is exactly that interleaving.
        var store = Store();
        using (var other = new SongsDbContext(_options))
        {
            other.Favourites.Add(new FavouriteRow
            {
                ProviderTrackId = "1",
                Title = "Winner",
                Artist = "Queen",
                Album = "A Night at the Opera",
                AddedAt = DateTimeOffset.UtcNow,
            });
            other.SaveChanges();
        }

        var result = store.Add(Song("1", "Loser"));

        // The caller gets the row that won, not an exception and not a duplicate.
        Assert.Equal("Winner", result.Title);
        Assert.Single(Store().Page(100));
    }

    [Fact]
    public void All_returns_newest_first()
    {
        Store().Add(Song("1", "first"));
        Store().Add(Song("2", "second"));
        Store().Add(Song("3", "third"));

        Assert.Equal(new[] { "third", "second", "first" }, Store().Page(100).Select(f => f.Title).ToArray());
    }

    [Fact]
    public void Remove_deletes_the_row_and_reports_success()
    {
        var saved = Store().Add(Song("1"));

        Assert.True(Store().Remove(saved.Id));
        Assert.Empty(Store().Page(100));
    }

    [Fact]
    public void Remove_is_false_for_an_unknown_id()
        => Assert.False(Store().Remove(999));

    [Fact]
    public void A_removed_track_can_be_added_again()
    {
        var first = Store().Add(Song("1"));
        Store().Remove(first.Id);

        var readded = Store().Add(Song("1"));

        Assert.NotEqual(first.Id, readded.Id); // a genuinely new row
        Assert.Single(Store().Page(100));
    }

    [Fact]
    public void Empty_database_returns_an_empty_list()
        => Assert.Empty(Store().Page(100));

    [Fact]
    public void A_missing_artwork_url_is_stored_as_null()
    {
        var saved = Store().Add(new SongResult("1", "T", "A", "B", null, null));

        Assert.Null(saved.ArtworkUrl);
        Assert.Null(Store().Page(100)[0].ArtworkUrl);
    }

    [Fact]
    public void Over_long_provider_text_is_truncated_rather_than_failing_the_add()
    {
        // Provider strings are third-party data of unbounded length; a 900-character title must not
        // turn into a failed add against an NVARCHAR(400) column.
        var saved = Store().Add(new SongResult("1", new string('t', 900), new string('a', 900), "Album", null, null));

        Assert.Equal(400, saved.Title.Length);
        Assert.Equal(400, saved.Artist.Length);
        Assert.Single(Store().Page(100));
    }
}
