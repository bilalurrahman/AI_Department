using System.Diagnostics.CodeAnalysis;

namespace Waitlist;

/// <summary>A public, PII-free snapshot of a waitlist entry.</summary>
public sealed record WaitlistEntry(string Email, int Position, string ReferralCode, int Referrals);

public interface IWaitlistStore
{
    /// <summary>
    /// Add <paramref name="email"/> to the waitlist. Idempotent per email: re-joining returns the
    /// same position and code and never changes the count. If <paramref name="referredByCode"/>
    /// matches an existing entry (and is not the joiner's own, and the joiner is new), that
    /// referrer's <c>Referrals</c> is incremented by one.
    /// </summary>
    WaitlistEntry Join(string email, string? referredByCode);

    bool TryGetByCode(string code, [NotNullWhen(true)] out WaitlistEntry? entry);

    int Count();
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

    public WaitlistEntry Join(string email, string? referredByCode)
    {
        email = email.Trim();
        lock (_lock)
        {
            if (_byEmail.TryGetValue(email, out var existing))
                return Snapshot(existing); // idempotent — no new row, no referral credit

            var position = _rows.Count + 1;
            var row = new Row { Email = email, Position = position, Code = ReferralCode.ForPosition(position) };
            _rows.Add(row);
            _byEmail[email] = row;
            _byCode[row.Code] = row;

            if (!string.IsNullOrEmpty(referredByCode)
                && _byCode.TryGetValue(referredByCode, out var referrer)
                && !ReferenceEquals(referrer, row))
            {
                referrer.Referrals++;
            }

            return Snapshot(row);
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

    private static WaitlistEntry Snapshot(Row r) => new(r.Email, r.Position, r.Code, r.Referrals);
}

/// <summary>
/// Deterministic, collision-free referral code from the 1-based position (base36, prefixed).
/// MVP note: this makes codes enumerable, so the public status endpoint exposes no PII. Opaque
/// codes are a later hardening slice (spec 002, risks).
/// </summary>
public static class ReferralCode
{
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyz";

    public static string ForPosition(int position)
    {
        if (position <= 0) throw new ArgumentOutOfRangeException(nameof(position));
        var n = position;
        var chars = new Stack<char>();
        while (n > 0)
        {
            chars.Push(Alphabet[n % 36]);
            n /= 36;
        }
        return "w-" + new string(chars.ToArray());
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
