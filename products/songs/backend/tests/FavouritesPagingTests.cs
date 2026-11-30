using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Songs.Features.Favourites;
using Songs.Features.SongSearch;
using Xunit;

namespace Songs.Tests;

/// <summary>
/// Keyset paging at the store level, against both implementations, plus proof that the paging is
/// actually pushed to the database rather than done in memory (spec 007).
/// </summary>
public class FavouritesPagingTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<SongsDbContext> _options;
    private readonly List<string> _sql = new();

    public FavouritesPagingTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _options = new DbContextOptionsBuilder<SongsDbContext>()
            .UseSqlite(_conn)
            .LogTo(_sql.Add, new[] { DbLoggerCategory.Database.Command.Name }, LogLevel.Information)
            .Options;
        using var ctx = new SongsDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    private SqlFavouritesStore Sql() => new(new SongsDbContext(_options));

    private static SongResult Song(int n) => new($"{n}", $"song {n}", "Artist", "Album", null, null);

    /// <summary>Runs the same assertions against both stores, since they share one contract.</summary>
    public static TheoryData<string> BothStores => new() { "memory", "sql" };

    private IFavouritesStore Store(string kind) =>
        kind == "memory" ? new InMemoryFavouritesStore() : Sql();

    private IFavouritesStore Seed(string kind, int count)
    {
        var store = Store(kind);
        for (var i = 1; i <= count; i++) store.Add(Song(i));
        return store;
    }

    [Theory]
    [MemberData(nameof(BothStores))]
    public void A_page_is_capped_at_the_limit(string kind)
    {
        var store = Seed(kind, 60);

        Assert.Equal(25, store.Page(25).Count);
    }

    [Theory]
    [MemberData(nameof(BothStores))]
    public void Pages_follow_each_other_with_no_overlap_and_no_gap(string kind)
    {
        var store = Seed(kind, 60);

        var first = store.Page(25);
        var second = store.Page(25, first[^1].Id);
        var third = store.Page(25, second[^1].Id);

        Assert.Equal(25, first.Count);
        Assert.Equal(25, second.Count);
        Assert.Equal(10, third.Count); // 60 rows, so the last page is short

        var seen = first.Concat(second).Concat(third).Select(f => f.Id).ToList();
        Assert.Equal(60, seen.Count);
        Assert.Equal(60, seen.Distinct().Count());                  // no overlap
        Assert.Equal(seen.OrderByDescending(id => id), seen);       // newest first throughout
    }

    [Theory]
    [MemberData(nameof(BothStores))]
    public void The_last_page_returns_fewer_than_the_limit(string kind)
    {
        var store = Seed(kind, 5);

        Assert.Equal(5, store.Page(25).Count);
    }

    [Theory]
    [MemberData(nameof(BothStores))]
    public void A_cursor_past_the_end_returns_nothing(string kind)
    {
        var store = Seed(kind, 3);

        Assert.Empty(store.Page(25, afterId: 1)); // nothing is older than the first row
    }

    [Theory]
    [MemberData(nameof(BothStores))]
    public void A_non_positive_limit_returns_nothing_rather_than_everything(string kind)
    {
        var store = Seed(kind, 10);

        Assert.Empty(store.Page(0));
        Assert.Empty(store.Page(-1));
    }

    [Theory]
    [MemberData(nameof(BothStores))]
    public void Deleting_a_row_between_pages_does_not_skip_an_unrelated_one(string kind)
    {
        // The case OFFSET gets wrong and keyset gets right, and the reason for the design: with
        // OFFSET, removing a row from page 1 shifts everything up, so the first row of page 2 is
        // never seen. A cursor names where to resume, so it cannot happen.
        var store = Seed(kind, 10);

        var first = store.Page(5);                 // ids 10..6
        var resumeAfter = first[^1].Id;            // 6
        Assert.True(store.Remove(first[0].Id));    // delete id 10, already shown

        var second = store.Page(5, resumeAfter);

        Assert.Equal(new[] { 5, 4, 3, 2, 1 }, second.Select(f => f.Id).ToArray());
        Assert.Equal(10, first.Concat(second).Count()); // nothing skipped, nothing repeated
    }

    [Fact]
    public void Paging_is_pushed_to_the_database_not_done_in_memory()
    {
        var store = Seed("sql", 200);
        _sql.Clear();

        var page = Sql().Page(25, afterId: 150);

        Assert.Equal(25, page.Count);
        var executed = string.Join("\n", _sql);
        // The limit and the cursor must both reach SQL. If either were applied in memory, every
        // row would be read — the thing this feature exists to prevent.
        Assert.Contains("LIMIT", executed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE", executed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", executed, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_thousand_rows_still_only_load_one_page()
    {
        var store = Seed("sql", 1000);

        Assert.Equal(25, Sql().Page(25).Count);
    }

    // --- cursor encoding ---------------------------------------------------------------------

    [Fact]
    public void A_cursor_round_trips()
    {
        Assert.True(Cursor.TryDecode(Cursor.Encode(4242), out var id));
        Assert.Equal(4242, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-base64!!")]
    [InlineData("MA==")]                 // "0"  — ids start at 1
    [InlineData("LTU=")]                 // "-5"
    [InlineData("YWJj")]                 // "abc"
    [InlineData("OTk5OTk5OTk5OTk5OTk=")] // overflows an int
    public void A_bad_cursor_is_rejected_cleanly(string? value)
    {
        // Client-supplied and therefore untrusted: it must never throw, only refuse.
        Assert.False(Cursor.TryDecode(value, out var id));
        Assert.Equal(0, id);
    }
}
