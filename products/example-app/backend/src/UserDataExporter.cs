using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ExampleApp.Export;

/// <summary>
/// Spec 001: serialize a user's own records. The scope filter is the security boundary —
/// a user's export must contain ONLY their records.
/// Slice 1 JSON · slice 2 endpoint · slice 3 CSV · later: async/blob delivery, re-auth, audit.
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

    /// <summary>Number of records owned by the user — used for audit row counts.</summary>
    public static int CountOwned(string userId, IEnumerable<UserRecord> allRecords) =>
        allRecords.Count(r => r.OwnerUserId == userId);

    /// <summary>RFC 4180 CSV of the user's own records, header first. Values are quoted when needed.</summary>
    public static string ExportCsv(string userId, IEnumerable<UserRecord> allRecords)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var sb = new StringBuilder();
        sb.Append("Id,OwnerUserId,Name\r\n");
        foreach (var r in allRecords.Where(r => r.OwnerUserId == userId))
        {
            sb.Append(Field(r.Id.ToString(CultureInfo.InvariantCulture))).Append(',')
              .Append(Field(r.OwnerUserId)).Append(',')
              .Append(Field(r.Name)).Append("\r\n");
        }
        return sb.ToString();
    }

    // Quote a field when it contains a comma, quote, CR or LF; escape embedded quotes by doubling.
    private static string Field(string value) =>
        value.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
}
