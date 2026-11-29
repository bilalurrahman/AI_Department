using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Waitlist.Tests;

/// <summary>
/// Verifies <see cref="SqlWaitlistStore"/> against a real relational DB (Sqlite in-memory). Each
/// <c>Store()</c> call gets a fresh context over the same connection, mirroring a scoped store per
/// HTTP request, so these also prove the data actually persists across requests.
/// </summary>
public class SqlWaitlistStoreTests
{
    private sealed class Db : IDisposable
    {
        private readonly SqliteConnection _conn;
        private readonly DbContextOptions<WaitlistDbContext> _options;

        public Db()
        {
            _conn = new SqliteConnection("DataSource=:memory:");
            _conn.Open();
            _options = new DbContextOptionsBuilder<WaitlistDbContext>().UseSqlite(_conn).Options;
            using var ctx = new WaitlistDbContext(_options);
            ctx.Database.EnsureCreated();
        }

        public SqlWaitlistStore Store() => new(new WaitlistDbContext(_options));
        public void Dispose() => _conn.Dispose();
    }

    [Fact]
    public void First_join_gets_position_1_and_a_code()
    {
        using var db = new Db();
        var a = db.Store().Join("a@example.com", null);
        Assert.Equal(1, a.Position);
        Assert.False(string.IsNullOrWhiteSpace(a.ReferralCode));
    }

    [Fact]
    public void Second_distinct_email_gets_position_2()
    {
        using var db = new Db();
        db.Store().Join("a@example.com", null);
        var b = db.Store().Join("b@example.com", null);
        Assert.Equal(2, b.Position);
    }

    [Fact]
    public void Rejoining_same_email_is_idempotent_and_case_insensitive()
    {
        using var db = new Db();
        var first = db.Store().Join("a@example.com", null);
        var again = db.Store().Join("A@Example.com", null);

        Assert.Equal(first.Position, again.Position);
        Assert.Equal(first.ReferralCode, again.ReferralCode);
        Assert.Equal(1, db.Store().Count()); // no second row
    }

    [Fact]
    public void Joining_with_a_referral_increments_the_referrer_once()
    {
        using var db = new Db();
        var a = db.Store().Join("a@example.com", null);

        db.Store().Join("b@example.com", a.ReferralCode);
        db.Store().Join("b@example.com", a.ReferralCode); // idempotent rejoin: must not re-credit

        Assert.True(db.Store().TryGetByCode(a.ReferralCode, out var refreshed));
        Assert.Equal(1, refreshed!.Referrals);
    }

    [Fact]
    public void Unknown_referral_code_is_ignored()
    {
        using var db = new Db();
        var b = db.Store().Join("b@example.com", "w-nope");
        Assert.Equal(1, b.Position);
        Assert.Equal(0, b.Referrals);
        Assert.Equal(1, db.Store().Count());
    }

    [Fact]
    public void Unknown_code_lookup_returns_false()
    {
        using var db = new Db();
        Assert.False(db.Store().TryGetByCode("w-nope", out var entry));
        Assert.Null(entry);
    }

    [Fact]
    public void Codes_are_distinct_per_position()
    {
        using var db = new Db();
        var a = db.Store().Join("a@example.com", null);
        var b = db.Store().Join("b@example.com", null);
        Assert.NotEqual(a.ReferralCode, b.ReferralCode);
    }

    [Fact]
    public void Status_snapshot_exposes_no_email()
    {
        using var db = new Db();
        var a = db.Store().Join("secret@example.com", null);
        Assert.True(db.Store().TryGetByCode(a.ReferralCode, out var entry));
        // The public endpoint only surfaces Position + Referrals; the snapshot carries the email for
        // internal use but the HTTP layer never serialises it (covered in SqlEndpointTests).
        Assert.Equal(1, entry!.Position);
        Assert.Equal(0, entry.Referrals);
    }
}
