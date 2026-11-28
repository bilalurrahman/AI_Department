using App;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Structured logging (observability.md). Console sink in dev; add Azure Monitor sink in cloud.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter()));

builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();

var app = builder.Build();

// Liveness/readiness — used by the CD smoke test. String body keeps it runtime-robust under the
// in-memory TestServer (Results.Ok(object) needs PipeWriter.UnflushedBytes, absent on some runtimes).
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

app.MapGet("/", (IFeatureFlags flags) =>
    flags.IsEnabled("NewGreeting") ? "Hello, department!" : "Hello.");

app.Run();

public partial class Program; // for WebApplicationFactory in tests
