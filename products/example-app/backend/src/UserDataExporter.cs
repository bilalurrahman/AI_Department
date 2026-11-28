using System.Text.Json;

namespace ExampleApp.Export;

/// <summary>
/// Slice 1 of spec 001: serialize a user's own records to JSON.
/// The scope filter is the security boundary — a user's export must contain ONLY their records.
/// Later slices add CSV, async job + blob delivery, re-auth, and audit logging.
/// </summary>
public static class UserDataExporter
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static string ExportJson(string userId, IEnumerable<UserRecord> allRecords)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var owned = allRecords.Where(r => r.OwnerUserId == userId).ToArray();
        return JsonSerializer.Serialize(owned, Options);
    }
}
