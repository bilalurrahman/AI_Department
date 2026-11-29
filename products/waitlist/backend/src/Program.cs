using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Waitlist;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Structured logging (observability.md). Console sink in dev; add Azure Monitor sink in cloud.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter()));

builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();

// Email sender. Default logs and sends nothing (dev/CI/no-provider); a real provider sender is wired
// via config in an owner-gated step (spec 003).
builder.Services.AddSingleton<IEmailSender, LoggingEmailSender>();

// Store selection: SQL Server when a connection string is configured (prod/staging), else the
// in-memory store (local dev and tests). Schema is owned by db/migrations — the app never creates it.
var connectionString = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<WaitlistDbContext>(o => o.UseSqlServer(connectionString));
    builder.Services.AddScoped<IWaitlistStore, SqlWaitlistStore>();
}
else
{
    builder.Services.AddSingleton<IWaitlistStore, InMemoryWaitlistStore>();
}

var app = builder.Build();

// Liveness/readiness — used by the CD smoke test. String body keeps it runtime-robust under the
// in-memory TestServer (Results.Ok(object) needs PipeWriter.UnflushedBytes, absent on some runtimes).
app.MapGet("/health", () => Results.Content("{\"status\":\"ok\"}", "application/json"));

static IResult Json(object value, int status) =>
    Results.Content(JsonSerializer.Serialize(value), "application/json", statusCode: status);

// How many entries the owner leaderboard returns. Configurable; a missing, non-numeric, or
// non-positive value falls back to the default (spec 004).
static int LeaderboardSize(IConfiguration config)
{
    const int defaultSize = 10;
    return int.TryParse(config["Waitlist:LeaderboardSize"], out var n) && n > 0 ? n : defaultSize;
}

// Join the waitlist — behind the Waitlist flag (off => feature invisible => 404). Idempotent per email.
app.MapPost("/waitlist", async (HttpContext ctx, IFeatureFlags flags, IWaitlistStore store,
    IEmailSender email, IConfiguration config, ILoggerFactory loggerFactory) =>
{
    if (!flags.IsEnabled("Waitlist"))
        return Results.NotFound();

    var req = await ctx.Request.ReadFromJsonAsync<JoinRequest>();
    if (!EmailValidation.IsValid(req?.Email))
        return Json(new { error = "a valid email is required" }, StatusCodes.Status400BadRequest);

    var outcome = store.Join(req!.Email!, req.Ref);

    // Confirmation email: new joiners only, behind the WaitlistEmails flag. Best-effort — a send
    // failure never fails the join; failures are logged without the address (PII).
    if (outcome.IsNew && flags.IsEnabled("WaitlistEmails"))
    {
        var baseUrl = config["Waitlist:PublicBaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = $"{ctx.Request.Scheme}://{ctx.Request.Host}";

        var message = WaitlistConfirmation.Build(req.Email!, outcome.Position, outcome.ReferralCode, baseUrl);
        try
        {
            await email.SendAsync(message, ctx.RequestAborted);
        }
        catch (Exception ex)
        {
            loggerFactory.CreateLogger("Waitlist.Email")
                .LogWarning(ex, "Confirmation email failed for {Recipient}", EmailMasking.Mask(req.Email));
        }
    }

    return Json(
        new { position = outcome.Position, referralCode = outcome.ReferralCode, referrals = outcome.Referrals },
        StatusCodes.Status201Created);
});

// Public status by referral code — no PII (codes are enumerable in the MVP).
app.MapGet("/waitlist/{code}", (string code, IFeatureFlags flags, IWaitlistStore store) =>
{
    if (!flags.IsEnabled("Waitlist"))
        return Results.NotFound();

    return store.TryGetByCode(code, out var entry)
        ? Json(new { position = entry.Position, referrals = entry.Referrals }, StatusCodes.Status200OK)
        : Results.NotFound();
});

// Owner view: how many people are waiting. Owner-only — fail closed: with no key configured the
// endpoint is not exposed (404); with a key, a non-matching/absent credential is 401.
app.MapGet("/waitlist/stats", (HttpContext ctx, IFeatureFlags flags, IWaitlistStore store, IConfiguration config) =>
{
    if (!flags.IsEnabled("Waitlist"))
        return Results.NotFound();

    var configuredKey = config["Waitlist:StatsApiKey"];
    if (!OwnerAuth.IsConfigured(configuredKey))
        return Results.NotFound();
    if (!OwnerAuth.IsAuthorized(OwnerAuth.ExtractKey(ctx.Request.Headers), configuredKey))
        return Results.Unauthorized();

    // Leaderboard projection drops the email by construction — opaque codes + counts only, no PII.
    var topReferrers = store.TopReferrers(LeaderboardSize(config))
        .Select(e => new { code = e.ReferralCode, referrals = e.Referrals, position = e.Position })
        .ToList();

    return Json(new { total = store.Count(), topReferrers }, StatusCodes.Status200OK);
});

app.Run();

public sealed record JoinRequest(string? Email, string? Ref);

public partial class Program; // for WebApplicationFactory in tests
