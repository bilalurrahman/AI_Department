namespace Dashboard.Infrastructure;

/// <summary>
/// Drops the cached GitHub snapshot so the next read asks GitHub.
/// </summary>
/// <remarks>
/// Infrastructure and not a feature folder on purpose: the thing it clears is the cross-cutting
/// <see cref="GitHubReader"/> cache that every slice reads through, so it belongs to no one
/// feature. It is the only way a client can clear it — <c>DraftCommands</c> calls
/// <c>Invalidate()</c> directly after creating an issue, and this exposes the same action to the
/// one button that needs it (spec 011).
///
/// It is a write in the sense that it mutates a cache, which is why it is a POST and why the query
/// handlers' "cannot write" rule is untouched: this clears a cache, it does not record a status.
/// It reads nothing and starts no process; the reads that follow the click do the work.
/// </remarks>
public static class RefreshEndpoint
{
    public static WebApplication MapRefresh(this WebApplication app)
    {
        app.MapPost("/api/refresh", (GitHubReader github) =>
        {
            github.Invalidate();
            return Http.Json(new { invalidated = true });
        });

        return app;
    }
}
