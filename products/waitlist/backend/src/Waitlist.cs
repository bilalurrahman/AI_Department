using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Waitlist;

/// <summary>A public, PII-free snapshot of a waitlist entry.</summary>
public sealed record WaitlistEntry(string Email, int Position, string ReferralCode, int Referrals);

/// <summary>
/// Result of a join: the entry plus whether this call created it (<c>IsNew</c> true) or returned an
/// existing one (idempotent rejoin). Passthrough members let callers read the entry's fields
/// directly. See ADR 0003.
/// </summary>
public readonly record struct JoinOutcome(WaitlistEntry Entry, bool IsNew)
{
    public int Position => Entry.Position;
    public string ReferralCode => Entry.ReferralCode;
    public int Referrals => Entry.Referrals;
}

public interface IWaitlistStore
{
    /// <summary>
    /// Add <paramref name="email"/> to the waitlist. Idempotent per email: re-joining returns the
    /// same position and code, never changes the count, and reports <c>IsNew = false</c>. If
    /// <paramref name="referredByCode"/> matches an existing entry (and is not the joiner's own, and
    /// the joiner is new), that referrer's <c>Referrals</c> is incremented by one.
    /// </summary>
    JoinOutcome Join(string email, string? referredByCode);

    bool TryGetByCode(string code, [NotNullWhen(true)] out WaitlistEntry? entry);

    int Count();

    /// <summary>
    /// The entries with the most referrals: only those with <c>Referrals &gt;= 1</c>, ordered by
    /// <c>Referrals</c> descending then <c>Position</c> ascending (earlier joiners first on a tie),
    /// capped at <paramref name="limit"/>. A non-positive <paramref name="limit"/> returns an empty
    /// list. See ADR 0004.
    /// </summary>
    IReadOnlyList<WaitlistEntry> TopReferrers(int limit);
}

/// <summary>Thread-safe in-memory store. Swap for SQL + the <c>db/</c> migrations in a later slice.</summary>
public sealed class InMemoryWaitlistStore : IWaitlistStore
{
    private sealed class Row
    {
        public required string Email { get; init; }
        public required int Position { get; init; }
        public required string Code { get; init; }
        public int Referrals { get; set; }
    }

    private readonly object _lock = new();
    private readonly List<Row> _rows = new();
    private readonly Dictionary<string, Row> _byEmail = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Row> _byCode = new(StringComparer.Ordinal);

    public JoinOutcome Join(string email, string? referredByCode)
    {
        email = email.Trim();
        lock (_lock)
        {
            if (_byEmail.TryGetValue(email, out var existing))
                return new JoinOutcome(Snapshot(existing), IsNew: false); // idempotent — no new row, no credit

            var position = _rows.Count + 1;
            string code;
            do { code = ReferralCode.NewOpaque(); } while (_byCode.ContainsKey(code));
            var row = new Row { Email = email, Position = position, Code = code };
            _rows.Add(row);
            _byEmail[email] = row;
            _byCode[row.Code] = row;

            if (!string.IsNullOrEmpty(referredByCode)
                && _byCode.TryGetValue(referredByCode, out var referrer)
                && !ReferenceEquals(referrer, row))
            {
                referrer.Referrals++;
            }

            return new JoinOutcome(Snapshot(row), IsNew: true);
        }
    }

    public bool TryGetByCode(string code, [NotNullWhen(true)] out WaitlistEntry? entry)
    {
        lock (_lock)
        {
            if (code is not null && _byCode.TryGetValue(code, out var row))
            {
                entry = Snapshot(row);
                return true;
            }
            entry = null;
            return false;
        }
    }

    public int Count()
    {
        lock (_lock) { return _rows.Count; }
    }

    public IReadOnlyList<WaitlistEntry> TopReferrers(int limit)
    {
        if (limit <= 0) return Array.Empty<WaitlistEntry>();
        lock (_lock)
        {
            return _rows
                .Where(r => r.Referrals >= 1)
                .OrderByDescending(r => r.Referrals)
                .ThenBy(r => r.Position)
                .Take(limit)
                .Select(Snapshot)
                .ToList();
        }
    }

    private static WaitlistEntry Snapshot(Row r) => new(r.Email, r.Position, r.Code, r.Referrals);
}

/// <summary>
/// Opaque, high-entropy referral code: 80 random bits, Base32, "w-" prefix (e.g. "w-k7q2…", 18
/// chars). NOT derived from position, so codes are not enumerable and leak nothing about queue
/// order. Uniqueness is enforced by the store (and the DB unique index); callers regenerate on the
/// astronomically rare collision. Hardening slice (spec 002, risks).
/// </summary>
public static class ReferralCode
{
    // RFC 4648 Base32 lowercase, no padding — URL-safe and visually unambiguous.
    private const string Base32 = "abcdefghijklmnopqrstuvwxyz234567";

    public static string NewOpaque()
    {
        Span<byte> bytes = stackalloc byte[10]; // 80 bits
        RandomNumberGenerator.Fill(bytes);

        var chars = new char[16]; // 80 / 5 bits per Base32 char
        ulong buffer = 0;
        var bits = 0;
        var idx = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                chars[idx++] = Base32[(int)((buffer >> bits) & 0x1F)];
            }
        }
        return "w-" + new string(chars);
    }
}

public static class EmailValidation
{
    /// <summary>Light structural check (one @, a dotted domain) — not full RFC 5322.</summary>
    public static bool IsValid(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        email = email.Trim();
        if (email.Contains(' ')) return false;

        var at = email.IndexOf('@');
        if (at <= 0 || at != email.LastIndexOf('@') || at == email.Length - 1) return false;

        var domain = email[(at + 1)..];
        return domain.Contains('.') && !domain.StartsWith('.') && !domain.EndsWith('.');
    }
}
