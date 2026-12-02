using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Pipeline;

public sealed record EvalTask(string Task, string Status, string? Detail);

/// <param name="Total">
/// The number of cases the suite actually ran. Not countable from the script: several checks loop
/// over fixtures and record one result per case, so the 22 `record` names in `evals/run.sh`
/// produce 32 results. A static count would have been a confident wrong number.
/// </param>
public sealed record EvalRun(
    bool Ran,
    int Total,
    int Passed,
    int Failed,
    int PassRatePct,
    IReadOnlyList<EvalTask> Tasks,
    string? Error,
    DateTimeOffset At);

/// <summary>Runs the golden-task suite. Faked in tests; nothing else starts a process here.</summary>
public interface IEvalRunner
{
    Task<(bool Ok, string Stdout, string? Error)> RunAsync(CancellationToken ct = default);
}

/// <remarks>
/// The second and last process the dashboard starts, after `gh`. Fixed argv, no input from the
/// request reaches it, and the working directory is the repository root it was given — the same
/// command the owner would type.
/// <para>
/// It is never run on a page load. Measured at <b>2m40s</b> on Windows (the suite shells out per
/// fixture, and process creation is slow there); CI runs the same script on Linux much faster. A
/// view that re-ran it on every refresh would be a denial of service against the owner's own
/// machine, and the UI says the cost before the click rather than after it.
/// </para>
/// </remarks>
public sealed class EvalRunner(RepoFiles files) : IEvalRunner
{
    public async Task<(bool Ok, string Stdout, string? Error)> RunAsync(CancellationToken ct = default)
    {
        var script = files.Resolve("evals/run.sh");
        if (script is null || !File.Exists(script))
        {
            return (false, "", "evals/run.sh is not in this repository");
        }

        var psi = new ProcessStartInfo("bash")
        {
            WorkingDirectory = files.Root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        // ArgumentList, not a command string, for the same reason as `gh`: one argv element each.
        psi.ArgumentList.Add("evals/run.sh");

        // A hung script would otherwise hold the request open forever, and disposing the Process
        // does not kill it. Ten minutes is four times the measured 2m40s.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));

        try
        {
            using var process = Process.Start(psi);
            if (process is null) return (false, "", "could not start bash");

            try
            {
                var stdout = await process.StandardOutput.ReadToEndAsync(timeout.Token);
                var stderr = await process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                return (true, stdout, stdout.Trim().Length == 0 ? Trim(stderr) : null);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                return (false, "", ct.IsCancellationRequested
                    ? "the request was cancelled before the suite finished"
                    : "the eval suite did not finish within 10 minutes");
            }

        }
        catch (Exception ex)
        {
            // bash may simply not be installed. That is data the owner needs, not a 500.
            return (false, "", ex.Message);
        }
    }

    /// <summary>Best effort. A process that has already gone is not an error here.</summary>
    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // Nothing useful to do: the caller is already returning a failure.
        }
    }

    private static string Trim(string s) =>
        s.Length <= 2000 ? s : s[..2000] + "…";
}

public sealed record RunEvals;

public sealed class RunEvalsHandler(IEvalRunner runner)
{
    public async Task<EvalRun> Handle(RunEvals _, CancellationToken ct = default)
    {
        var (ok, stdout, error) = await runner.RunAsync(ct);
        if (!ok) return Failed(error ?? "the eval suite could not be run");

        // The script prints its JSON summary on the last line of stdout; the human-readable
        // report goes to stderr. Taking the last non-empty line rather than the whole stream means
        // a future banner or warning on stdout does not break the parse.
        var line = stdout
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(l => l.StartsWith('{'));
        if (line is null) return Failed(error ?? "the eval suite printed no JSON summary");

        try
        {
            var summary = JsonSerializer.Deserialize<EvalSummary>(line, Web);
            if (summary is null) return Failed("the eval summary was empty");
            return new EvalRun(
                Ran: true,
                Total: summary.Total,
                Passed: summary.Passed,
                Failed: summary.Failed,
                PassRatePct: summary.PassRatePct,
                Tasks: summary.Tasks ?? [],
                Error: null,
                At: DateTimeOffset.UtcNow);
        }
        catch (JsonException ex)
        {
            return Failed($"the eval summary could not be read: {ex.Message}");
        }
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static EvalRun Failed(string error) =>
        new(false, 0, 0, 0, 0, [], error, DateTimeOffset.UtcNow);

    /// <remarks>
    /// `pass_rate_pct` is the one snake_case key the script prints, so the Web naming policy does
    /// not find it. Without the attribute it parsed as 0 and the view showed "0%" beside "31 of 32
    /// passed" — a wrong number presented with full confidence, which a missing field would not
    /// have been. Found by a test, not by reading it.
    /// </remarks>
    private sealed record EvalSummary(
        int Total,
        int Passed,
        int Failed,
        [property: JsonPropertyName("pass_rate_pct")] int PassRatePct,
        List<EvalTask>? Tasks);
}
