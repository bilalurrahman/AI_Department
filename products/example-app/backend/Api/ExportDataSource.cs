using ExampleApp.Export;

namespace ExampleApp.Api;

/// <summary>Source of records to export. Slice 2 uses an in-memory stub; a later slice reads the DB.</summary>
public interface IExportDataSource
{
    IEnumerable<UserRecord> GetAll();
}

public sealed class InMemoryExportDataSource : IExportDataSource
{
    private static readonly UserRecord[] Seed =
    {
        new(1, "user-a", "A's first"),
        new(2, "user-b", "B's secret"),
        new(3, "user-a", "A's second"),
    };

    public IEnumerable<UserRecord> GetAll() => Seed;
}
