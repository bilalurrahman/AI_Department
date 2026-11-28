using System.Text.Json;
using ExampleApp.Export;
using Xunit;

namespace ExampleApp.Tests;

public class UserDataExporterTests
{
    private static readonly UserRecord[] All =
    {
        new(1, "user-a", "A's first"),
        new(2, "user-b", "B's secret"),
        new(3, "user-a", "A's second"),
    };

    [Fact]
    public void ExportJson_includes_only_the_requesting_users_records()
    {
        var json = UserDataExporter.ExportJson("user-a", All);
        var items = JsonSerializer.Deserialize<UserRecord[]>(json)!;

        Assert.Equal(2, items.Length);
        Assert.All(items, r => Assert.Equal("user-a", r.OwnerUserId));
        Assert.DoesNotContain(items, r => r.Name.Contains("secret"));
    }

    [Fact]
    public void ExportJson_for_user_with_no_records_is_empty_array()
    {
        var json = UserDataExporter.ExportJson("user-z", All);
        var items = JsonSerializer.Deserialize<UserRecord[]>(json)!;
        Assert.Empty(items);
    }
}
