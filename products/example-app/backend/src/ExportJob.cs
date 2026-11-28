namespace ExampleApp.Export;

public enum ExportJobStatus { Pending, Ready, Failed }

/// <summary>An asynchronous export request. When Ready, DownloadToken points at the stored blob.</summary>
public sealed class ExportJob
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required string UserId { get; init; }
    public required string Format { get; init; } // "json" | "csv"
    public ExportJobStatus Status { get; set; } = ExportJobStatus.Pending;
    public string? DownloadToken { get; set; }
}
