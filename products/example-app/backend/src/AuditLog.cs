using System.Collections.Concurrent;

namespace ExampleApp.Export;

/// <summary>One audited action. Spec 001: log every export (who, when, format, row counts).</summary>
public sealed record AuditEntry(DateTimeOffset At, string UserId, string Action, string? Format, int RecordCount);

public interface IAuditLog
{
    void Record(AuditEntry entry);
    IReadOnlyList<AuditEntry> Entries { get; }
}

/// <summary>In-memory audit sink (simulation). Real deployment writes to a durable, append-only store.</summary>
public sealed class InMemoryAuditLog : IAuditLog
{
    private readonly ConcurrentQueue<AuditEntry> _entries = new();
    public void Record(AuditEntry entry) => _entries.Enqueue(entry);
    public IReadOnlyList<AuditEntry> Entries => _entries.ToArray();
}
