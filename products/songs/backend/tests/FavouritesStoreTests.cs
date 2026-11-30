using Xunit;

using Songs.Features.Favourites;
using Songs.Features.SongSearch;

namespace Songs.Tests;

public class FavouritesStoreTests
{
    private static SongResult Song(string id, string title = "T") =>
        new(id, title, "Artist", "Album", "https://example.com/a.jpg", "https://example.com/p.m4a");

    [Fact]
    public void Add_returns_the_stored_favourite()
    {
        var store = new InMemoryFavouritesStore();

        var fav = store.Add(Song("1", "Bohemian Rhapsody"));

        Assert.True(fav.Id > 0);
        Assert.Equal("1", fav.ProviderTrackId);
        Assert.Equal("Bohemian Rhapsody", fav.Title);
        Assert.Single(store.Page(100));
    }

    [Fact]
    public void Adding_the_same_track_twice_is_idempotent()
    {
        var store = new InMemoryFavouritesStore();

        var first = store.Add(Song("1"));
        var again = store.Add(Song("1"));

        Assert.Equal(first.Id, again.Id);
        Assert.Single(store.Page(100)); // no duplicate, no error
    }

    [Fact]
    public void All_returns_newest_first()
    {
        var store = new InMemoryFavouritesStore();

        store.Add(Song("1", "first"));
        store.Add(Song("2", "second"));
        store.Add(Song("3", "third"));

        Assert.Equal(new[] { "third", "second", "first" }, store.Page(100).Select(f => f.Title).ToArray());
    }

    [Fact]
    public void Remove_deletes_the_entry_and_reports_success()
    {
        var store = new InMemoryFavouritesStore();
        var fav = store.Add(Song("1"));

        Assert.True(store.Remove(fav.Id));
        Assert.Empty(store.Page(100));
    }

    [Fact]
    public void Remove_is_false_for_an_unknown_id()
    {
        var store = new InMemoryFavouritesStore();
        Assert.False(store.Remove(999));
    }

    [Fact]
    public void A_removed_track_can_be_added_again()
    {
        var store = new InMemoryFavouritesStore();
        var first = store.Add(Song("1"));
        store.Remove(first.Id);

        var readded = store.Add(Song("1"));

        // The idempotency index must have been cleared on remove, or this would return the stale entry.
        Assert.NotEqual(first.Id, readded.Id);
        Assert.Single(store.Page(100));
    }

    [Fact]
    public void Empty_store_returns_an_empty_list()
        => Assert.Empty(new InMemoryFavouritesStore().Page(100));
}
