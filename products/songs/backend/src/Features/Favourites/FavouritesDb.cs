using Microsoft.EntityFrameworkCore;
using Songs.Features.SongSearch;

namespace Songs.Features.Favourites;

/// <summary>
/// One persisted favourite. <see cref="ProviderTrackId"/> carries a unique index — that index, not
/// the read in <see cref="SqlFavouritesStore.Add"/>, is what actually enforces "one row per track".
/// </summary>
public sealed class FavouriteRow
{
    public int Id { get; set; }
    public required string ProviderTrackId { get; set; }
    public required string Title { get; set; }
    public required string Artist { get; set; }
    public required string Album { get; set; }
    public string? ArtworkUrl { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

/// <summary>EF Core context for Songs. Schema is owned by <c>db/migrations</c> in prod.</summary>
public sealed class SongsDbContext : DbContext
{
    public SongsDbContext(DbContextOptions<SongsDbContext> options) : base(options) { }

    public DbSet<FavouriteRow> Favourites => Set<FavouriteRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var e = model.Entity<FavouriteRow>();
        e.ToTable("Favourites");
        e.HasKey(x => x.Id);
        // Lengths are generous but bounded: this is third-party text, so it does not get a free
        // NVARCHAR(MAX). Over-long values are truncated by the store before they reach here.
        e.Property(x => x.ProviderTrackId).HasMaxLength(64).IsRequired();
        e.Property(x => x.Title).HasMaxLength(400).IsRequired();
        e.Property(x => x.Artist).HasMaxLength(400).IsRequired();
        e.Property(x => x.Album).HasMaxLength(400).IsRequired();
        e.Property(x => x.ArtworkUrl).HasMaxLength(2048);
        e.HasIndex(x => x.ProviderTrackId).IsUnique();
    }
}

/// <summary>
/// SQL-backed <see cref="IFavouritesStore"/>, with the same contract as the in-memory store:
/// idempotent per provider track id, newest first, delete by id. Selected at startup when a
/// connection string is configured.
/// </summary>
/// <remarks>
/// Idempotency is enforced by the unique index on <c>ProviderTrackId</c>, not by the read that
/// precedes the insert. Two requests can both pass that read — a double click in the UI is exactly
/// that race — so the losing insert is caught and resolved by returning the row that won. The
/// caller sees the contract hold either way. See ADR 0006.
/// </remarks>
public sealed class SqlFavouritesStore : IFavouritesStore
{
    private readonly SongsDbContext _db;

    public SqlFavouritesStore(SongsDbContext db) => _db = db;

    public Favourite Add(SongResult song)
    {
        var trackId = Clamp(song.ProviderTrackId, 64);

        var existing = _db.Favourites.FirstOrDefault(x => x.ProviderTrackId == trackId);
        if (existing is not null)
            return Snapshot(existing); // already there — no duplicate, no error

        var row = new FavouriteRow
        {
            ProviderTrackId = trackId,
            Title = Clamp(song.Title, 400),
            Artist = Clamp(song.Artist, 400),
            Album = Clamp(song.Album, 400),
            ArtworkUrl = song.ArtworkUrl is null ? null : Clamp(song.ArtworkUrl, 2048),
            AddedAt = DateTimeOffset.UtcNow,
        };
        _db.Favourites.Add(row);

        try
        {
            _db.SaveChanges();
        }
        catch (DbUpdateException)
        {
            // Someone inserted this track between the read above and this write. Stop tracking the
            // row that lost, then hand back the one that won.
            _db.Entry(row).State = EntityState.Detached;
            var winner = _db.Favourites.AsNoTracking().FirstOrDefault(x => x.ProviderTrackId == trackId);
            if (winner is null)
                throw; // not the uniqueness race — a real failure, so let it surface
            return Snapshot(winner);
        }

        return Snapshot(row);
    }

    /// <remarks>
    /// Keyset paging, not OFFSET. `WHERE Id &lt; @afterId ORDER BY Id DESC` is a range seek on the
    /// primary key, so page 40 costs what page 1 costs; OFFSET makes the database walk and discard
    /// every skipped row. It is also stable under deletion — removing a row between page fetches
    /// shifts an OFFSET window and makes it skip an unrelated entry, while a keyset cursor still
    /// names exactly where to resume.
    ///
    /// The key is Id, not AddedAt: Id is a monotonic identity column, so it IS insertion order and
    /// never ties, whereas two adds in the same tick share an AddedAt. Sqlite also cannot ORDER BY
    /// a DateTimeOffset at all, so sorting on AddedAt would work on SQL Server and throw on the
    /// provider the tests run against. That total order is what makes a cursor meaningful.
    /// </remarks>
    public IReadOnlyList<Favourite> Page(int limit, int? afterId = null)
    {
        if (limit <= 0) return Array.Empty<Favourite>();

        IQueryable<FavouriteRow> q = _db.Favourites;
        // Branch in C# rather than writing `afterId == null || x.Id < afterId`, which would push a
        // null check into the SQL and spoil the index seek.
        if (afterId is int a) q = q.Where(x => x.Id < a);

        // Ordering and limit are both pushed to the database: at most `limit` rows ever load.
        return q.OrderByDescending(x => x.Id)
            .Take(limit)
            .Select(x => new Favourite(x.Id, x.ProviderTrackId, x.Title, x.Artist, x.Album, x.ArtworkUrl, x.AddedAt))
            .ToList();
    }

    public bool Remove(int id)
    {
        var row = _db.Favourites.FirstOrDefault(x => x.Id == id);
        if (row is null) return false;

        _db.Favourites.Remove(row);
        _db.SaveChanges();
        return true;
    }

    /// <summary>
    /// Provider text is third-party data of unbounded length. Truncate to the column width rather
    /// than letting the database reject the insert and turn a long title into a failed add.
    /// </summary>
    private static string Clamp(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static Favourite Snapshot(FavouriteRow r) =>
        new(r.Id, r.ProviderTrackId, r.Title, r.Artist, r.Album, r.ArtworkUrl, r.AddedAt);
}
