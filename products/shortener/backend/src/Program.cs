using System.Text.Json;
using Shortener;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Structured logging (observability.md). Console sink in dev; add Azure Monitor sink in cloud.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter()));

builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSingleton<ILinkStore, InMemoryLinkStore>();

var app = builder.Build();

// Liveness/readiness — used by the CD smoke test. String body keeps it runtime-robust under the
// in-memory TestServer (Results.Ok(object) needs PipeWriter.UnflushedBytes, absent on some runtimes).
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

app.MapGet("/", (IFeatureFlags flags) =>
    flags.IsEnabled("NewGreeting") ? "Hello, department!" : "Hello.");

// Shorten a URL — behind the LinkShortener flag (off => feature invisible => 404).
app.MapPost("/links", async (HttpContext ctx, IFeatureFlags flags, ILinkStore store) =>
{
    if (!flags.IsEnabled("LinkShortener"))
        return Results.NotFound();

    var req = await ctx.Request.ReadFromJsonAsync<ShortenRequest>();
    if (!UrlValidation.IsValidHttpUrl(req?.Url))
        return Results.Content(
            JsonSerializer.Serialize(new { error = "url must be an absolute http(s) URL" }),
            "application/json", statusCode: StatusCodes.Status400BadRequest);

    var code = store.Add(req!.Url!);
    var body = JsonSerializer.Serialize(new { code, shortUrl = $"/l/{code}" });
    return Results.Content(body, "application/json", statusCode: StatusCodes.Status201Created);
});

// Resolve a short code -> redirect to the original URL.
app.MapGet("/l/{code}", (string code, ILinkStore store) =>
    store.TryGet(code, out var url) ? Results.Redirect(url) : Results.NotFound());

app.Run();

public sealed record ShortenRequest(string? Url);

public partial class Program; // for WebApplicationFactory in tests
