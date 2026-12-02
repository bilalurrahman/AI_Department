using System.Diagnostics;
using System.Text.Json;

namespace Dashboard.Infrastructure;

/// <summary>Outcome of one `gh` invocation. A failure is data, never an exception.</summary>
/// <remarks>
/// GitHub being unreachable is the normal case on a laptop, not an error condition: the dashboard
/// has to keep rendering everything it reads from disk. Returning a result forces each caller to
/// decide what to show, where a thrown exception would blank the whole page.
/// </remarks>
public sealed record GhResult(bool Ok, string Stdout, string? Error)
{
    public static GhResult Failed(string error) => new(false, "", error);
}

public interface IGh
{
    /// <summary>True when the `gh` CLI is installed and authenticated.</summary>
    bool Available { get; }

    /// <summary>
    /// Runs `gh` with each argument passed separately. Arguments are values, never command text.
    /// </summary>
    Task<GhResult> RunAsync(IReadOnlyList<string> args, CancellationToken ct = default);
}

public sealed class GhCli(ILogger<GhCli> log) : IGh
{
    // Probed once. `gh` does not appear or disappear while the dashboard is running, and probing
    // per request would add a process launch to every page load.
    private readonly Lazy<bool> _available = new(() => Probe(log));

    public bool Available => _available.Value;

    public async Task<GhResult> RunAsync(IReadOnlyList<string> args, CancellationToken ct = default)
    {
        if (args.Count == 0) return GhResult.Failed("no arguments");
        if (!Available) return GhResult.Failed("the gh CLI is not available or not authenticated");

        try
        {
            using var p = Start(args);
            // Read both pipes before waiting: a child that fills the stderr buffer while we wait
            // on exit would deadlock.
            var stdout = p.StandardOutput.ReadToEndAsync(ct);
            var stderr = p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            var outText = await stdout;
            var errText = await stderr;

            if (p.ExitCode == 0) return new GhResult(true, outText, null);

            // gh writes the useful part to stderr. Trimmed to one line: it is rendered to the
            // owner, and a page-long dump of a git error is not an explanation.
            var first = errText.Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim();
            log.LogWarning("gh {Command} exited {Code}: {Error}", args[0], p.ExitCode, first);
            return GhResult.Failed(first ?? $"gh exited {p.ExitCode}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "gh {Command} could not be run", args[0]);
            return GhResult.Failed(ex.Message);
        }
    }

    /// <summary>
    /// Builds the process. Separate so the argv-safety test can assert on what is passed without
    /// launching anything.
    /// </summary>
    internal static ProcessStartInfo StartInfo(IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo("gh")
        {
            // UseShellExecute false plus ArgumentList, never a single Arguments string: issue
            // titles and bodies reach this method and must cross as one argv element each. A
            // shell string would make `;` and `$(...)` in an issue title executable.
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }

    private static Process Start(IReadOnlyList<string> args) =>
        Process.Start(StartInfo(args)) ?? throw new InvalidOperationException("gh did not start");

    private static bool Probe(ILogger log)
    {
        try
        {
            using var p = Start(["auth", "status"]);
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(10_000);
            if (p.HasExited && p.ExitCode == 0) return true;
            log.LogInformation("gh is installed but not authenticated — GitHub data will be unavailable");
            return false;
        }
        catch (Exception ex)
        {
            log.LogInformation("gh is not available ({Reason}) — GitHub data will be unavailable", ex.Message);
            return false;
        }
    }
}

/// <summary>Deserialises `gh --json` output, turning malformed JSON into an explicit failure.</summary>
public static class GhJson
{
    private static readonly JsonSerializerOptions Options =
        new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };

    public static (IReadOnlyList<T> Items, string? Error) List<T>(GhResult result)
    {
        if (!result.Ok) return ([], result.Error);
        if (string.IsNullOrWhiteSpace(result.Stdout)) return ([], null);
        try
        {
            return (JsonSerializer.Deserialize<List<T>>(result.Stdout, Options) ?? [], null);
        }
        catch (JsonException ex)
        {
            return ([], $"could not read gh output: {ex.Message}");
        }
    }
}
