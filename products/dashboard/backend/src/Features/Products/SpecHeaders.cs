using System.Globalization;
using System.Text.RegularExpressions;

namespace Dashboard.Features.Products;

/// <param name="Product">
/// As written in the spec. Compared case-insensitively against product directory names because the
/// seven existing specs say `Waitlist`, `waitlist`, `Songs` and `example-app` interchangeably.
/// </param>
/// <param name="TicketNumber">
/// The issue the spec came from, or null when the spec records `none (...)`. Null is a real answer,
/// not missing data: specs 001-004 came straight from the owner.
/// </param>
/// <param name="HasTicketField">
/// False only for a spec written before `Ticket:` became required (GT-031). Distinguished from a
/// `none` ticket so the UI can say "not recorded" rather than claim there was no request.
/// </param>
public sealed record Spec(
    string Path,
    int Number,
    string Title,
    string Status,
    string Product,
    bool HasTicketField,
    int? TicketNumber,
    string? TicketNote);

public static partial class SpecHeaders
{
    // "# Spec 008: Department dashboard — one local view ..." -> 8, "Department dashboard — ..."
    [GeneratedRegex(@"^#\s*Spec\s*(\d+)\s*:\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TitleLine();

    // Tolerates the bold variants already in the specs ("**Status:** Shipped").
    [GeneratedRegex(@"^\**Status:?\**:?\s*\**\s*(Draft|Approved|Shipped)", RegexOptions.IgnoreCase)]
    private static partial Regex StatusLine();

    [GeneratedRegex(@"^\**Owner:.*?Product:\s*\**\s*([^\s*]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ProductLine();

    [GeneratedRegex(@"^Ticket:\s*(?:#(\d+)|none\s*\((.*)\))", RegexOptions.IgnoreCase)]
    private static partial Regex TicketLine();

    // 008-department-dashboard.md -> 8. The filename is the fallback when the heading is malformed.
    [GeneratedRegex(@"^(\d+)-")]
    private static partial Regex FileNumber();

    /// <summary>
    /// Parses a spec's header. Returns null only when the file has no recognisable spec heading,
    /// so a stray note dropped into docs/specs cannot appear as an item with blank fields.
    /// </summary>
    public static Spec? Parse(string repoRelativePath, IReadOnlyList<string> lines)
    {
        string? title = null, status = null, product = null, ticketNote = null;
        int? number = null, ticketNumber = null;
        var hasTicket = false;

        // Header only. The body of a shipped spec quotes its own status and ticket in prose, and
        // reading that would make the first paragraph override the header it is describing.
        foreach (var raw in lines.Take(15))
        {
            var line = raw.TrimEnd('\r');

            if (title is null && TitleLine().Match(line) is { Success: true } t)
            {
                number = int.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture);
                title = t.Groups[2].Value;
                continue;
            }
            if (status is null && StatusLine().Match(line) is { Success: true } s)
            {
                status = Capitalise(s.Groups[1].Value);
                continue;
            }
            if (product is null && ProductLine().Match(line) is { Success: true } p)
            {
                product = p.Groups[1].Value;
                continue;
            }
            if (!hasTicket && TicketLine().Match(line) is { Success: true } k)
            {
                hasTicket = true;
                if (k.Groups[1].Success)
                {
                    ticketNumber = int.Parse(k.Groups[1].Value, CultureInfo.InvariantCulture);
                }
                else
                {
                    ticketNote = k.Groups[2].Value.Trim();
                }
            }
        }

        if (title is null) return null;

        number ??= FileNumber().Match(System.IO.Path.GetFileName(repoRelativePath)) is { Success: true } f
            ? int.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture)
            : 0;

        return new Spec(
            repoRelativePath,
            number.Value,
            title,
            // A spec with no parseable status is reported as such, not defaulted to Draft: GT-024
            // exists because an unstated status must not look like a stated one.
            status ?? "Unknown",
            product ?? "Unknown",
            hasTicket,
            ticketNumber,
            ticketNote);
    }

    private static string Capitalise(string word) =>
        char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
}
