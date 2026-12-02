using Dashboard.Infrastructure;

namespace Dashboard.Features.Pipeline;

/// <param name="Result">
/// `success`, `failure`, `cancelled`, `skipped` … or null while the run has not finished. Never
/// an empty string: `gh` reports one for a run in progress, and rendering that as a result would
/// show a running job as an unknown outcome.
/// </param>
public sealed record RunRef(
    string Workflow,
    string? Result,
    bool Running,
    string? Branch,
    string? Sha,
    string? Title,
    string? Url,
    DateTimeOffset? CreatedAt);

/// <param name="Latest">
/// The newest run of this workflow inside the window. Null is impossible here — a workflow only
/// appears because it has one — but a workflow absent from the list means "no run in the window",
/// never "never ran".
/// </param>
public sealed record WorkflowState(
    string Name,
    RunRef Latest,
    IReadOnlyList<RunRef> Recent,
    int Passed,
    int Failed,
    int Running);

/// <param name="EvalGate">
/// The run of the workflow that blocks regressions, called out because it is the one check whose
/// failure means the department's own rules were broken rather than a product. Null when no run of
/// it is inside the window.
/// </param>
/// <param name="Window">What the list can and cannot see, in words, so a gap is not read as green.</param>
public sealed record PipelineView(
    IReadOnlyList<WorkflowState> Workflows,
    RunRef? EvalGate,
    string Window,
    bool GitHubAvailable,
    string? GitHubError);

public static class Runs
{
    /// <summary>
    /// The workflow that runs the golden-task suite. Matched on a substring because the workflow's
    /// display name is prose and may be reworded; a rename to something without "eval" in it only
    /// loses the call-out, and the workflow still appears in the list below it.
    /// </summary>
    private const string EvalWorkflow = "eval";

    public static RunRef ToRef(GhRun run) => new(
        Workflow: run.WorkflowName ?? "(unnamed workflow)",
        Result: run.Result,
        Running: run.Running,
        Branch: run.HeadBranch,
        Sha: run.HeadSha,
        Title: run.DisplayTitle,
        Url: run.Url,
        CreatedAt: run.CreatedAt);

    /// <summary>
    /// Workflows in the run window, each with its newest run first. Ordered by that run's time, so
    /// whatever just happened is at the top.
    /// </summary>
    public static IReadOnlyList<WorkflowState> Workflows(IReadOnlyList<GhRun> runs)
    {
        return runs
            .Select(ToRef)
            .GroupBy(r => r.Workflow)
            .Select(g =>
            {
                var recent = g.OrderByDescending(r => r.CreatedAt ?? DateTimeOffset.MinValue).ToList();
                return new WorkflowState(
                    Name: g.Key,
                    Latest: recent[0],
                    Recent: recent,
                    // Counted over the window only. A workflow with no failures here may well have
                    // failed before it, which is what Window says out loud.
                    Passed: recent.Count(r => r.Result == "success"),
                    Failed: recent.Count(r => r.Result is "failure" or "timed_out"),
                    Running: recent.Count(r => r.Running));
            })
            .OrderByDescending(w => w.Latest.CreatedAt ?? DateTimeOffset.MinValue)
            .ToList();
    }

    public static RunRef? EvalGate(IReadOnlyList<WorkflowState> workflows) =>
        workflows.FirstOrDefault(w =>
            w.Name.Contains(EvalWorkflow, StringComparison.OrdinalIgnoreCase))?.Latest;
}
