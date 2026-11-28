using ExampleApp.Api;
using ExampleApp.Export;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSingleton<IExportDataSource, InMemoryExportDataSource>();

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
    var format = ctx.Request.Query["format"].ToString();
    return format.Equals("csv", StringComparison.OrdinalIgnoreCase)
        ? Results.Content(UserDataExporter.ExportCsv(userId, records), "text/csv")
        : Results.Content(UserDataExporter.ExportJson(userId, records), "application/json");
});

app.Run();

public partial class Program; // expose for WebApplicationFactory in tests
