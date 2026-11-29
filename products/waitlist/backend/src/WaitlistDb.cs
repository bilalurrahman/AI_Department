using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace Waitlist;

/// <summary>
/// One persisted waitlist row. <see cref="NormalizedEmail"/> (upper-invariant) backs the
/// case-insensitive unique index so idempotency does not depend on the database collation.
/// </summary>
public sealed class WaitlistRow
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public int Position { get; set; }
    public required string Code { get; set; }
    public int Referrals { get; set; }
}

/// <summary>EF Core context for the waitlist. Schema is owned by <c>db/migrations</c> in prod.</summary>
public sealed class WaitlistDbContext : DbContext
{
    public WaitlistDbContext(DbContextOptions<WaitlistDbContext> options) : base(options) { }

    public DbSet<WaitlistRow> Entries => Set<WaitlistRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var e = model.Entity<WaitlistRow>();
        e.ToTable("WaitlistEntries");
        e.HasKey(x => x.Id);
        e.Property(x => x.Email).HasMaxLength(320).IsRequired();
        e.Property(x => x.NormalizedEmail).HasMaxLength(320).IsRequired();
        e.Property(x => x.Code).HasMaxLength(32).IsRequired();
        e.HasIndex(x => x.NormalizedEmail).IsUnique();
        e.HasIndex(x => x.Code).IsUnique();
    }
}

/// <summary>
/// SQL-backed <see cref="IWaitlistStore"/>. Same contract as the in-memory store: idempotent per
/// email, referral credit only for a brand-new joiner naming a valid, non-self referrer code, and a
/// PII-free snapshot out. Selected at startup when a connection string is configured.
/// </summary>
/// <remarks>
/// Codes are opaque and random (see <see cref="ReferralCode"/>). MVP note: position is
/// <c>Count + 1</c>, so two truly concurrent first-time joins can compute the same position (a
/// cosmetic duplicate); the unique indexes on email and code still hold. A DB sequence for position
/// is a later hardening step.
/// </remarks>
public sealed class SqlWaitlistStore : IWaitlistStore
{
    private readonly WaitlistDbContext _db;

    public SqlWaitlistStore(WaitlistDbContext db) => _db = db;

    public JoinOutcome Join(string email, string? referredByCode)
    {
        email = email.Trim();
        var normalized = email.ToUpperInvariant();

        var existing = _db.Entries.FirstOrDefault(x => x.NormalizedEmail == normalized);
        if (existing is not null)
            return new JoinOutcome(Snapshot(existing), IsNew: false); // idempotent — no new row, no credit

        var position = _db.Entries.Count() + 1;
        string code;
        do { code = ReferralCode.NewOpaque(); } while (_db.Entries.Any(x => x.Code == code));
        var row = new WaitlistRow
        {
            Email = email,
            NormalizedEmail = normalized,
            Position = position,
            Code = code,
            Referrals = 0,
        };
        _db.Entries.Add(row);

        if (!string.IsNullOrEmpty(referredByCode))
        {
            var referrer = _db.Entries.FirstOrDefault(x => x.Code == referredByCode);
            if (referrer is not null && referrer.NormalizedEmail != normalized)
                referrer.Referrals++;
        }

        _db.SaveChanges();
        return new JoinOutcome(Snapshot(row), IsNew: true);
    }

    public bool TryGetByCode(string code, [NotNullWhen(true)] out WaitlistEntry? entry)
    {
        if (code is not null)
        {
            var row = _db.Entries.FirstOrDefault(x => x.Code == code);
            if (row is not null)
            {
                entry = Snapshot(row);
                return true;
            }
        }
        entry = null;
        return false;
    }

    public int Count() => _db.Entries.Count();

    public IReadOnlyList<WaitlistEntry> TopReferrers(int limit)
    {
        if (limit <= 0) return Array.Empty<WaitlistEntry>();
        // Ordering + limit are pushed to the database (ORDER BY ... LIMIT); only the top rows load.
        return _db.Entries
            .Where(x => x.Referrals >= 1)
            .OrderByDescending(x => x.Referrals)
            .ThenBy(x => x.Position)
            .Take(limit)
            .Select(x => new WaitlistEntry(x.Email, x.Position, x.Code, x.Referrals))
            .ToList();
    }

    private static WaitlistEntry Snapshot(WaitlistRow r) => new(r.Email, r.Position, r.Code, r.Referrals);
}
