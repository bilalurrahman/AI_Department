// The one deliberate reference across slices: SongResult is the contract a search hit arrives in,
// and IFavouritesStore.Add takes it. Duplicating the type here would mean mapping between two
// identical records for no gain. Nothing else in this slice depends on SongSearch.
using Songs.Features.SongSearch;

namespace Songs.Features.Favourites;

/// <summary>A saved favourite. <see cref="ProviderTrackId"/> is the identity used for idempotency.</summary>
public sealed record Favourite(
    int Id,
    string ProviderTrackId,
    string Title,
    string Artist,
    string Album,
    string? ArtworkUrl,
    DateTimeOffset AddedAt);

/// <summary>
/// Stores the favourites list.
/// </summary>
/// <remarks>
/// There is no identity in the department yet, so this is ONE SHARED LIST, not a list per user — a
/// deliberate, recorded limitation (spec 006). Adding users later means adding an owner column,
/// which is a breaking data change. Until then the API must stay localhost/container-internal.
/// </remarks>
public interface IFavouritesStore
{
    /// <summary>
    /// Add a song. Idempotent per <see cref="SongResult.ProviderTrackId"/>: adding the same track
    /// again returns the existing entry and does not create a duplicate.
    /// </summary>
    Favourite Add(SongResult song);

    /// <summary>All favourites, newest first.</summary>
    IReadOnlyList<Favourite> All();

    /// <summary>Remove by id. False when the id is unknown.</summary>
    bool Remove(int id);
}

/// <summary>Thread-safe in-memory store. A SQL implementation lands in the next slice.</summary>
public sealed class InMemoryFavouritesStore : IFavouritesStore
{
    private readonly object _lock = new();
    private readonly List<Favourite> _rows = new();
    private readonly Dictionary<string, Favourite> _byTrackId = new(StringComparer.Ordinal);
    private int _nextId = 1;

    public Favourite Add(SongResult song)
    {
        lock (_lock)
        {
            if (_byTrackId.TryGetValue(song.ProviderTrackId, out var existing))
                return existing; // idempotent — no duplicate, no error

            var row = new Favourite(
                Id: _nextId++,
                ProviderTrackId: song.ProviderTrackId,
                Title: song.Title,
                Artist: song.Artist,
                Album: song.Album,
                ArtworkUrl: song.ArtworkUrl,
                AddedAt: DateTimeOffset.UtcNow);

            _rows.Add(row);
            _byTrackId[row.ProviderTrackId] = row;
            return row;
        }
    }

    public IReadOnlyList<Favourite> All()
    {
        lock (_lock)
        {
            // Newest first. Ids are monotonic, so they break ties when two adds share a timestamp.
            return _rows
                .OrderByDescending(f => f.AddedAt)
                .ThenByDescending(f => f.Id)
                .ToList();
        }
    }

    public bool Remove(int id)
    {
        lock (_lock)
        {
            var row = _rows.FirstOrDefault(f => f.Id == id);
            if (row is null) return false;

            _rows.Remove(row);
            _byTrackId.Remove(row.ProviderTrackId);
            return true;
        }
    }
}
