using Dashboard.Infrastructure;

namespace Dashboard.Features.Pipeline;

/// <summary>Query: the recent workflow runs, and which one is the eval gate.</summary>
public sealed record ListPipeline;

/// <summary>Query: merged pull requests grouped into notes. Optionally one product only.</summary>
public sealed record ListReleaseNotes(string? Product = null);

public sealed class ListPipelineHandler(GitHubReader github)
{
    public async Task<PipelineView> Handle(ListPipeline query, CancellationToken ct = default)
    {
        var snapshot = await github.SnapshotAsync(ct);
        var workflows = Runs.Workflows(snapshot.Runs);
        return new PipelineView(
            Workflows: workflows,
            EvalGate: Runs.EvalGate(workflows),
            Window: "GitHub's most recent 40 runs across every workflow and branch. A workflow "
                + "missing from this list has no run inside that window — it has not necessarily "
                + "never run. These are workflow conclusions, not job results, which is why there "
                + "is no Deploy stage in the journey view.",
            GitHubAvailable: snapshot.Available,
            GitHubError: snapshot.Error);
    }
}

public sealed class ListReleaseNotesHandler(GitHubReader github)
{
    public async Task<ReleaseNotesView> Handle(ListReleaseNotes query, CancellationToken ct = default)
        => ReleaseNotes.Build(await github.SnapshotAsync(ct), query.Product);
}

public static class PipelineEndpoints
{
    public static IServiceCollection AddPipeline(this IServiceCollection services)
    {
        services.AddSingleton<ListPipelineHandler>();
        services.AddSingleton<ListReleaseNotesHandler>();
        return services;
    }

    public static WebApplication MapPipeline(this WebApplication app)
    {
        app.MapGet("/api/pipeline", async (ListPipelineHandler handler, CancellationToken ct) =>
            Http.Json(await handler.Handle(new ListPipeline(), ct)));

        app.MapGet("/api/release-notes", async (
            string? product, ListReleaseNotesHandler handler, CancellationToken ct) =>
            Http.Json(await handler.Handle(new ListReleaseNotes(product), ct)));

        return app;
    }
}
