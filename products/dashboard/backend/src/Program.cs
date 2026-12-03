using Dashboard.Features.Drafts;
using Dashboard.Features.Journey;
using Dashboard.Features.Pipeline;
using Dashboard.Features.Products;
using Dashboard.Infrastructure;

// Composition root. Builds, registers and maps; it holds no feature logic apart from /health.
// Adding a feature means adding a folder under Features/ plus an AddXxx and a MapXxx here.
//
// No MediatR: department tooling is exempt (ADR 0008). Endpoints call their handler directly.
// Vertical slices and CQRS still apply — every handler here is a query and cannot write.

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability();

// Localhost only. The dashboard runs with the owner's `gh` credentials and has no authentication
// of its own, so binding anything else would hand those credentials to the network (spec 008).
// Set through configuration rather than hardcoded, so a test host can still pick its own port —
// but the default is never a wildcard.
builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://127.0.0.1:5090");

// The repository this dashboard reports on. Discovered by walking up from the working directory,
// overridable for tests and for running the binary from elsewhere. Failing to find it is fatal and
// says so: a dashboard pointed at nothing would render four empty products and look merely idle.
var repoRoot = builder.Configuration["RepoRoot"]
    ?? RepoFiles.Discover(Directory.GetCurrentDirectory())
    ?? throw new InvalidOperationException(
        "Could not find the department repository (a directory holding both products/ and "
        + "docs/specs/). Run from inside a checkout, or set RepoRoot.");

builder.Services.AddSingleton(new RepoFiles(repoRoot));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IGh, GhCli>();
builder.Services.AddSingleton<GitHubReader>();

builder.Services.AddProducts();
builder.Services.AddJourney();
builder.Services.AddDrafts(builder.Configuration);
builder.Services.AddPipeline();

var app = builder.Build();

app.UseObservability();

// String body, not Results.Ok(object): the in-memory TestServer used by the integration tests
// needs PipeWriter.UnflushedBytes for object serialisation and some runtimes lack it. The eval
// gate (INV-health-robust) enforces this shape across every product.
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

app.MapProducts();
app.MapJourney();
app.MapDrafts();
app.MapPipeline();
app.MapRefresh();

app.Run();

public partial class Program; // for WebApplicationFactory in tests
