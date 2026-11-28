using ExampleApp.Export;
using Xunit;

namespace ExampleApp.Tests;

public class CsvExportTests
{
    private static readonly UserRecord[] All =
    {
        new(1, "user-a", "A's first"),
        new(2, "user-b", "B's secret"),
        new(3, "user-a", "A's second"),
    };

    [Fact]
    public void ExportCsv_has_header_and_only_the_callers_rows()
    {
        var csv = UserDataExporter.ExportCsv("user-a", All);
        var lines = csv.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

        Assert.Equal("Id,OwnerUserId,Name", lines[0]);
        Assert.Equal(3, lines.Length); // header + 2 rows
        Assert.Contains("1,user-a,A's first", lines);
        Assert.Contains("3,user-a,A's second", lines);
        Assert.DoesNotContain(lines, l => l.Contains("secret"));
    }

    [Fact]
    public void ExportCsv_escapes_commas_quotes_and_newlines()
    {
        var records = new[] { new UserRecord(7, "user-a", "He said \"hi\", ok\nnext") };
        var csv = UserDataExporter.ExportCsv("user-a", records);
        var rows = csv.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

        // Header, then one quoted field with doubled quotes and the embedded newline preserved inside quotes.
        Assert.Equal("Id,OwnerUserId,Name", rows[0]);
        Assert.Contains("7,user-a,\"He said \"\"hi\"\", ok", csv);
    }

    [Fact]
    public void ExportCsv_for_user_with_no_records_is_header_only()
    {
        var csv = UserDataExporter.ExportCsv("user-z", All);
        Assert.Equal("Id,OwnerUserId,Name", csv.Replace("\r\n", "\n").TrimEnd('\n'));
    }
}
