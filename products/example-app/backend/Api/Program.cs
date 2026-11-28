using System.Text.Json;
using ExampleApp.Api;
using ExampleApp.Export;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSingleton<IExportDataSource, InMemoryExportDataSource>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<IBlobStore, InMemoryBlobStore>();
builder.Services.AddSingleton<IStepUpTokens, InMemoryStepUpTokens>();
builder.Services.AddSingleton<IAuditLog, InMemoryAuditLog>();
builder.Services.AddSingleton<IUserCredentials, InMemoryUserCredentials>();
builder.Services.AddSingleton<ExportJobService>();

// Slice 5: a step-up token is valid for a short window after re-authentication.
var stepUpTtl = TimeSpan.FromMinutes(5);

static string NormalizeFormat(string? f) =>
    string.Equals(f, "csv", StringComparison.OrdinalIgnoreCase) ? "csv" : "json";

// The caller's identity comes from a validated step-up token, never from a client-supplied header.
static string? CallerFromStepUp(HttpContext ctx, IStepUpTokens tokens)
{
    const string scheme = "StepUp ";
    var header = ctx.Request.Headers.Authorization.ToString();
    if (!header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        return null;
    return tokens.TryResolve(header[scheme.Length..].Trim(), out var userId) ? userId : null;
}

var app = builder.Build();

// String body (not Results.Ok(object)) so it works under the in-memory TestServer on
// newer .NET runtimes — the INV-health-robust eval guards this. See docs/department/EVALS.md.
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

// Slice 5: re-authenticate (step up) to obtain a short-lived token used for exports.
app.MapPost("/auth/step-up", async (HttpContext ctx, IUserCredentials creds, IStepUpTokens tokens,
    IAuditLog audit, IClock clock) =>
{
    var req = await ctx.Request.ReadFromJsonAsync<StepUpRequest>();
    if (req is null || string.IsNullOrWhiteSpace(req.UserId) || !creds.Verify(req.UserId, req.Password ?? ""))
        return Results.Unauthorized();

    var token = tokens.Issue(req.UserId, clock.UtcNow + stepUpTtl);
    audit.Record(new AuditEntry(clock.UtcNow, req.UserId, "step-up", null, 0));
    var body = JsonSerializer.Serialize(new { token, expiresInSeconds = (int)stepUpTtl.TotalSeconds });
    return Results.Content(body, "application/json");
});

// Synchronous export (slices 2–3). A disabled feature is invisible (404); an enabled one still needs
// a valid step-up token (401). The user id comes from the token, so it cannot be spoofed.
app.MapGet("/export", (HttpContext ctx, IFeatureFlags flags, IExportDataSource data,
    IStepUpTokens tokens, IAuditLog audit, IClock clock) =>
{
    if (!flags.IsEnabled("SelfServeExport"))
        return Results.NotFound();

    var userId = CallerFromStepUp(ctx, tokens);
    if (userId is null)
        return Results.Unauthorized();

    var records = data.GetAll();
    var format = NormalizeFormat(ctx.Request.Query["format"]);
    audit.Record(new AuditEntry(clock.UtcNow, userId, "export", format, UserDataExporter.CountOwned(userId, records)));

    return format == "csv"
        ? Results.Content(UserDataExporter.ExportCsv(userId, records), "text/csv")
        : Results.Content(UserDataExporter.ExportJson(userId, records), "application/json");
});

// Asynchronous export (slice 4). POST creates a job; the client polls it, then downloads from a
// time-limited link. The job records its own audit entry when processed.
app.MapPost("/export", (HttpContext ctx, IFeatureFlags flags, ExportJobService jobs, IStepUpTokens tokens) =>
{
    if (!flags.IsEnabled("SelfServeExport"))
        return Results.NotFound();

    var userId = CallerFromStepUp(ctx, tokens);
    if (userId is null)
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
