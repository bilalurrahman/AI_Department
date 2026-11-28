using System.Collections.Concurrent;
using System.Text;
using ExampleApp.Export;

namespace ExampleApp.Api;

/// <summary>
/// Orchestrates asynchronous exports (slice 4). In this in-memory simulation the "worker" runs the
/// job inline on Create; a real deployment enqueues the job and a separate worker processes it,
/// writing to blob storage and notifying the user. Either way the client polls the job then downloads.
/// </summary>
public sealed class ExportJobService(IExportDataSource data, IBlobStore blobs, IClock clock, IAuditLog audit)
{
    public static readonly TimeSpan DownloadTtl = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, ExportJob> _jobs = new();

    public ExportJob Create(string userId, string format)
    {
        var job = new ExportJob { UserId = userId, Format = format };
        _jobs[job.Id] = job;
        Process(job); // simulation: process immediately. Real deployment: queue + background worker.
        return job;
    }

    public ExportJob? Get(string id) => _jobs.TryGetValue(id, out var job) ? job : null;

    private void Process(ExportJob job)
    {
        var records = data.GetAll();
        var (payload, contentType) = job.Format == "csv"
            ? (UserDataExporter.ExportCsv(job.UserId, records), "text/csv")
            : (UserDataExporter.ExportJson(job.UserId, records), "application/json");

        job.DownloadToken = blobs.Put(Encoding.UTF8.GetBytes(payload), contentType, clock.UtcNow + DownloadTtl);
        job.Status = ExportJobStatus.Ready;

        audit.Record(new AuditEntry(clock.UtcNow, job.UserId, "export", job.Format,
            UserDataExporter.CountOwned(job.UserId, records)));
    }
}
