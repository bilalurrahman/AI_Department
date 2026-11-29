using Serilog;
using Songs.Features.Favourites;
using Songs.Features.SongSearch;
using Songs.Infrastructure;

// Composition root. This file wires the application together and maps each slice's endpoints; it
// holds no feature logic. Adding a feature means adding a folder under Features/ and two lines
// here — not editing anything another feature also depends on (spec 007).

var builder = WebApplication.CreateBuilder(args);

// Structured logging (observability.md). Console sink in dev; add Azure Monitor sink in cloud.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter()));

builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSongSearch(builder.Configuration);
builder.Services.AddFavourites(builder.Configuration);

var app = builder.Build();

// Liveness/readiness — used by the CD smoke test. Not a feature, and not behind the flag. String
// body keeps it runtime-robust under the in-memory TestServer (Results.Ok(object) needs
// PipeWriter.UnflushedBytes, absent on some runtimes); the eval gate enforces this.
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

app.MapSongSearch();
app.MapFavourites();

app.Run();

public partial class Program; // for WebApplicationFactory in tests
