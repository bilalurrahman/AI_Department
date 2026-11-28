using System.Text.Json;
using ExampleApp.Api;
using ExampleApp.Export;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSingleton<IExportDataSource, InMemoryExportDataSource>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<IBlobStore, InMemoryBlobStore>();
builder.Services.AddSingleton<ExportJobService>();

static string NormalizeFormat(string? f) =>
    string.Equals(f, "csv", StringComparison.OrdinalIgnoreCase) ? "csv" : "json";

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Slice 2: export the caller's own data as JSON, behind the SelfServeExport flag.
// Order matters: a disabled feature is invisible (404); an enabled one still needs a caller (401).
// A later slice replaces the X-User-Id header with real step-up re-authentication.
app.MapGet("/export", (HttpContext ctx, IFeatureFlags flags, IExportDataSource data) =>
{
    if (!flags.IsEnabled("SelfServeExport"))
        return Results.NotFound();

    var userId = ctx.Request.Headers["X-User-Id"].ToString();
    if (string.IsNullOrWhiteSpace(userId))
        return Results.Unauthorized();

    var records = data.GetAll();
    return NormalizeFormat(ctx.Request.Query["format"]) == "csv"
        ? Results.Content(UserDataExporter.ExportCsv(userId, records), "text/csv")
        : Results.Content(UserDataExporter.ExportJson(userId, records), "application/json");
});

// Slice 4: asynchronous export. POST creates a job (processed in the background in a real
// deployment); the client polls the job, then downloads from a time-limited link (24h).
app.MapPost("/export", (HttpContext ctx, IFeatureFlags flags, ExportJobService jobs) =>
{
    if (!flags.IsEnabled("SelfServeExport"))
        return Results.NotFound();

    var userId = ctx.Request.Headers["X-User-Id"].ToString();
    if (string.IsNullOrWhiteSpace(userId))
        return Results.Unauthorized();

    var job = jobs.Create(userId, NormalizeFormat(ctx.Request.Query["format"]));
    ctx.Response.Headers.Location = $"/export/jobs/{job.Id}";
    var body = JsonSerializer.Serialize(new { jobId = job.Id, status = job.Status.ToString() });
    return Results.Content(body, "application/json", statusCode: StatusCodes.Status202Accepted);
});

app.MapGet("/export/jobs/{id}", (string id, IFeatureFlags flags, ExportJobService jobs) =>
{
    if (!flags.IsEnabled("SelfServeExport"))
        return Results.NotFound();

    var job = jobs.Get(id);
    if (job is null)
        return Results.NotFound();

    var downloadUrl = job.Status == ExportJobStatus.Ready ? $"/export/download/{job.DownloadToken}" : null;
    var body = JsonSerializer.Serialize(new { status = job.Status.ToString(), downloadUrl });
    return Results.Content(body, "application/json");
});

// The download link is self-authorizing via the opaque token and stops working once it expires.
app.MapGet("/export/download/{token}", (string token, IBlobStore blobs) =>
    blobs.TryGet(token, out var blob)
        ? Results.File(blob.Content, blob.ContentType)
        : Results.StatusCode(StatusCodes.Status410Gone));

app.Run();

public partial class Program; // expose for WebApplicationFactory in tests
