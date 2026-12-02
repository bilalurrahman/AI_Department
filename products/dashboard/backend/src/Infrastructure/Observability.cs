using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Serilog;
using Serilog.Context;
using Serilog.Formatting.Compact;

namespace Dashboard.Infrastructure;

/// <summary>
/// Logs, request metrics and error tracking for every product built from this template
/// (PLAYBOOK 9.4, docs/department/observability.md). Cross-cutting, so it lives in
/// Infrastructure/ and <c>Program.cs</c> keeps two lines: AddObservability, UseObservability.
/// </summary>
/// <remarks>
/// No new dependency: Serilog.AspNetCore was already referenced, and the exception handler is
/// .NET 8's own <see cref="IExceptionHandler"/>. Everything here works with no cloud account.
/// <para>
/// shortcut: request rate, latency and error rate are derived from the request-completion log
/// rather than exported as metrics, upgrade to an exporter when there is a backend to scrape
/// them (Azure Monitor — GO-LIVE.md §2). Logs are the honest local answer; a /metrics endpoint
/// pointing at nothing would not be.
/// </para>
/// </remarks>
public static class Observability
{
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        // JSON to stdout, so the container runtime collects it and a log shipper needs no parser.
        // Add a cloud sink here, do not replace the console one.
        builder.Host.UseSerilog((ctx, cfg) => cfg
            .ReadFrom.Configuration(ctx.Configuration)
            .Enrich.FromLogContext()
            .WriteTo.Console(new CompactJsonFormatter()));

        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
        return builder;
    }

    public static WebApplication UseObservability(this WebApplication app)
    {
        // Outermost: no exception escapes an endpoint unhandled (backend/CLAUDE.md).
        app.UseExceptionHandler();

        // Every log line downstream carries the trace id, so one user report maps to one request.
        app.Use(async (ctx, next) =>
        {
            using (LogContext.PushProperty("TraceId", TraceId(ctx)))
            {
                await next();
            }
        });

        // One structured line per request: method, path, status, elapsed ms.
        app.UseSerilogRequestLogging();
        return app;
    }

    internal static string TraceId(HttpContext ctx) =>
        Activity.Current?.TraceId.ToString() ?? ctx.TraceIdentifier;

    /// <summary>
    /// A request path with control characters removed, for a log line.
    /// </summary>
    /// <remarks>
    /// `HttpRequest.Path` is percent-decoded, so `%0a` in a URL arrives as a real newline and
    /// would end the log line early — the attacker then writes the rest of the file. Serilog's
    /// named properties stop a format-string attack but not that, which is what CodeQL flagged on
    /// PR #110. Truncated as well: a path is bounded in practice, a log line should be too.
    /// </remarks>
    internal static string SafePath(PathString path)
    {
        var value = path.HasValue ? path.Value! : "";
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= 2048 ? clean : clean[..2048] + "…";
    }
}

/// <summary>Records unhandled exceptions, then lets ProblemDetails write the response.</summary>
public sealed class UnhandledExceptionHandler(ILogger<UnhandledExceptionHandler> log)
    : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        log.LogError(ex, "Unhandled exception on {Method} {Path} (trace {TraceId})",
            ctx.Request.Method, Observability.SafePath(ctx.Request.Path),
            Observability.TraceId(ctx));

        // false => the standard ProblemDetails 500 is returned. Deliberate: an exception message
        // can carry a schema name, a file path or a connection string, and the client gets none
        // of that. The trace id in the log is how the owner finds this exact failure.
        return ValueTask.FromResult(false);
    }
}
