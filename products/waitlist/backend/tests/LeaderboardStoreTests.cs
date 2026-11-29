using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Waitlist.Tests;

/// <summary>
/// Store-level behaviour of <see cref="IWaitlistStore.TopReferrers"/>, run against both the in-memory
/// store and <see cref="SqlWaitlistStore"/> (Sqlite in-memory) so the two provably rank identically.
/// Referral counts are built the only way the store allows — by joining N people with a referrer's
/// code — so the tests exercise the real increment path, not hand-set fields. See ADR 0004.
/// </summary>
public class LeaderboardStoreTests
{
    // --- SQL harness (mirrors SqlWaitlistStoreTests): fresh context per op over one shared connection.
    private sealed class SqlDb : IDisposable
    {
        private readonly SqliteConnection _conn;
        private readonly DbContextOptions<WaitlistDbContext> _options;

        public SqlDb()
        {
            _conn = new SqliteConnection("DataSource=:memory:");
            _conn.Open();
            _options = new DbContextOptionsBuilder<WaitlistDbContext>().UseSqlite(_conn).Options;
            using var ctx = new WaitlistDbContext(_options);
            ctx.Database.EnsureCreated();
        }

        public IWaitlistStore Store() => new SqlWaitlistStore(new WaitlistDbContext(_options));
        public void Dispose() => _conn.Dispose();
    }

    private static Func<IWaitlistStore> InMemory()
    {
        var store = new InMemoryWaitlistStore();
        return () => store; // one singleton instance, like the app registration
    }

    private static string Join(Func<IWaitlistStore> store, string email)
        => store().Join(email, null).ReferralCode;

    // Give the entry owning <paramref name="referrerCode"/> exactly <paramref name="times"/> referrals.
    private static void Credit(Func<IWaitlistStore> store, string referrerCode, int times)
    {
        for (var i = 0; i < times; i++)
            store().Join($"{Guid.NewGuid():N}@example.com", referrerCode);
    }

    private static string[] TopCodes(Func<IWaitlistStore> store, int limit)
        => store().TopReferrers(limit).Select(e => e.ReferralCode).ToArray();

    // --- Scenarios (shared by both stores) ---

    private static void OrdersByReferralsDescAndExcludesZero(Func<IWaitlistStore> store)
    {
        var a = Join(store, "a@example.com"); // position 1
        var b = Join(store, "b@example.com"); // position 2
        var c = Join(store, "c@example.com"); // position 3
        Join(store, "d@example.com");         // position 4 — stays at 0 referrals
        Credit(store, a, 3);
        Credit(store, c, 2);
        Credit(store, b, 1);

        // Highest first; the zero-referral entry (d) is excluded entirely.
        Assert.Equal(new[] { a, c, b }, TopCodes(store, 10));
    }

    private static void TieBreaksByPositionAscending(Func<IWaitlistStore> store)
    {
        var a = Join(store, "a@example.com"); // position 1
        var b = Join(store, "b@example.com"); // position 2
        Credit(store, a, 2);
        Credit(store, b, 2); // equal referrals -> earlier position ranks first

        Assert.Equal(new[] { a, b }, TopCodes(store, 10));
    }

    private static void RespectsLimit(Func<IWaitlistStore> store)
    {
        var a = Join(store, "a@example.com");
        var b = Join(store, "b@example.com");
        var c = Join(store, "c@example.com");
        Credit(store, a, 3);
        Credit(store, b, 2);
        Credit(store, c, 1);

        Assert.Equal(new[] { a, b }, TopCodes(store, 2)); // only the top 2
    }

    private static void EmptyWhenNoReferrals(Func<IWaitlistStore> store)
    {
        Join(store, "a@example.com");
        Join(store, "b@example.com");
        Assert.Empty(store().TopReferrers(10));
    }

    private static void NonPositiveLimitReturnsEmpty(Func<IWaitlistStore> store)
    {
        var a = Join(store, "a@example.com");
        Credit(store, a, 1);
        Assert.Empty(store().TopReferrers(0));
        Assert.Empty(store().TopReferrers(-5));
    }

    // --- In-memory store ---

    [Fact] public void InMemory_orders_by_referrals_desc_and_excludes_zero() => OrdersByReferralsDescAndExcludesZero(InMemory());
    [Fact] public void InMemory_tie_breaks_by_position() => TieBreaksByPositionAscending(InMemory());
    [Fact] public void InMemory_respects_limit() => RespectsLimit(InMemory());
    [Fact] public void InMemory_empty_when_no_referrals() => EmptyWhenNoReferrals(InMemory());
    [Fact] public void InMemory_non_positive_limit_is_empty() => NonPositiveLimitReturnsEmpty(InMemory());

    // --- SQL store (Sqlite) ---

    [Fact] public void Sql_orders_by_referrals_desc_and_excludes_zero() { using var db = new SqlDb(); OrdersByReferralsDescAndExcludesZero(db.Store); }
    [Fact] public void Sql_tie_breaks_by_position() { using var db = new SqlDb(); TieBreaksByPositionAscending(db.Store); }
    [Fact] public void Sql_respects_limit() { using var db = new SqlDb(); RespectsLimit(db.Store); }
    [Fact] public void Sql_empty_when_no_referrals() { using var db = new SqlDb(); EmptyWhenNoReferrals(db.Store); }
    [Fact] public void Sql_non_positive_limit_is_empty() { using var db = new SqlDb(); NonPositiveLimitReturnsEmpty(db.Store); }
}
